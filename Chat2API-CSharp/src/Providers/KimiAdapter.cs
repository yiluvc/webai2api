using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Chat2API.Core;

namespace Chat2API.Providers;

/// <summary>
/// Kimi AI Adapter - Implements Kimi web API protocol
/// Supports Kimi-K2.6 and Kimi-K2.5 models with thinking mode and web search
/// </summary>
public class KimiAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _token;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string KimiApiBase = "https://www.kimi.com";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public KimiAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        _token = account.Credentials?.Token ?? account.Credentials?.ApiKey ?? "";
        
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
        
        SetupDefaultHeaders();
    }

    private void SetupDefaultHeaders()
    {
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("*/*");
        _httpClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br, zstd");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7");
        _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        _httpClient.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://www.kimi.com");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Google Chrome\";v=\"131\", \"Chromium\";v=\"131\", \"Not_A Brand\";v=\"24\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _httpClient.DefaultRequestHeaders.Add("Priority", "u=1, i");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            throw new Exception("Kimi Token not configured, please add Token in account settings");
        }

        if (TokenCache.TryGetValue(_token, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        try
        {
            // Try to refresh token if it's a refresh_token
            var requestUrl = $"{KimiApiBase}/api/auth/token/refresh";
            var response = await _httpClient.GetAsync(requestUrl);
            
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || 
                response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                throw new Exception("Token invalid or expired, please get a new Token");
            }

            response.EnsureSuccessStatusCode();
            var content = await response.Content.ReadAsStringAsync();
            var jsonDoc = JsonDocument.Parse(content);
            
            // Extract token from response
            string accessToken = _token; // For now, use the token as-is
            if (jsonDoc.RootElement.TryGetProperty("data", out var dataElem) &&
                dataElem.TryGetProperty("token", out var tokenElem))
            {
                accessToken = tokenElem.GetString() ?? _token;
            }

            var tokenInfo = new TokenInfo
            {
                AccessToken = accessToken,
                RefreshToken = _token,
                ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
            };

            TokenCache[_token] = tokenInfo;
            return accessToken;
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Failed to acquire token: {ex.Message}", ex);
        }
    }

    private async Task<string> CreateSessionAsync(string token)
    {
        var cacheKey = _account.Id;
        if (SessionCache.TryGetValue(cacheKey, out var cached) && 
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - cached.CreatedAt < SessionExpiryMs)
        {
            return cached.SessionId;
        }

        try
        {
            // Kimi uses gRPC-like protocol, session creation may vary
            // For now, generate a session ID
            var sessionId = $"kimi_{Guid.NewGuid():N}";
            
            var sessionInfo = new SessionInfo
            {
                SessionId = sessionId,
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            SessionCache[cacheKey] = sessionInfo;
            return sessionId;
        }
        catch (Exception ex)
        {
            throw new Exception($"Failed to create session: {ex.Message}", ex);
        }
    }

    public async Task<HttpResponseMessage> ChatCompletionAsync(ChatCompletionRequest request)
    {
        var token = await AcquireTokenAsync();
        var sessionId = await CreateSessionAsync(token);

        // Convert messages to Kimi format
        var kimiMessages = ConvertMessages(request.Messages);
        
        // Determine model and options
        var modelConfig = ResolveModelOptions(request.Model, request);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = modelConfig.ModelName,
            messages = kimiMessages,
            stream = request.Stream,
            temperature = request.Temperature ?? 0.7,
            max_tokens = request.MaxTokens,
            search_enabled = request.WebSearch ?? modelConfig.SearchEnabled,
            thinking_enabled = modelConfig.ThinkingEnabled
        };

        var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _httpClient.DefaultRequestHeaders.Add("Content-Type", "application/connect+json");

        var endpoint = $"{KimiApiBase}{_provider.ChatPath ?? "/apiv2/kimi.gateway.chat.v1.ChatService/Chat"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var kimiMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                kimiMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                kimiMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
                {
                    id = tc.Id,
                    type = "function",
                    function = new
                    {
                        name = tc.Function.Name,
                        arguments = tc.Function.Arguments
                    }
                });
            }
            
            result.Add(kimiMsg);
        }
        
        return result;
    }

    private ModelOptions ResolveModelOptions(string model, ChatCompletionRequest request)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Default options
        var options = new ModelOptions
        {
            ModelName = "kimi-k2.6",
            SearchEnabled = false,
            ThinkingEnabled = false
        };

        // Map model names
        if (lowerModel.Contains("k2.6") || lowerModel.Contains("kimi-k2.6"))
        {
            options.ModelName = "kimi-k2.6";
        }
        else if (lowerModel.Contains("k2.5") || lowerModel.Contains("kimi-k2.5"))
        {
            options.ModelName = "kimi-k2.5";
        }

        // Check for search/thinking flags in model name
        if (lowerModel.Contains("search"))
        {
            options.SearchEnabled = true;
        }
        
        if (lowerModel.Contains("think") || lowerModel.Contains("reason"))
        {
            options.ThinkingEnabled = true;
        }

        return options;
    }

    public async Task<bool> DeleteAllChatsAsync()
    {
        try
        {
            var token = await AcquireTokenAsync();
            // Kimi may not support bulk delete, implement based on API
            SessionCache.Clear();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsKimiProvider(Provider provider)
    {
        return provider.Id == "kimi" || provider.ApiEndpoint?.Contains("kimi.com") == true;
    }

    public static void ClearSessionCache(string accountId)
    {
        SessionCache.Remove(accountId);
    }

    private class TokenInfo
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public long ExpiresAt { get; set; }
    }

    private class SessionInfo
    {
        public string SessionId { get; set; } = "";
        public long CreatedAt { get; set; }
    }

    private class ModelOptions
    {
        public string ModelName { get; set; } = "";
        public bool SearchEnabled { get; set; }
        public bool ThinkingEnabled { get; set; }
    }
}

/// <summary>
/// Interface for provider adapters
/// </summary>
public interface IProviderAdapter
{
    Task<HttpResponseMessage> ChatCompletionAsync(ChatCompletionRequest request);
    Task<bool> DeleteAllChatsAsync();
}
