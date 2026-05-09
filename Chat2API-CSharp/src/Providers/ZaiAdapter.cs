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
/// Z.ai Adapter - Implements Z.ai web API protocol
/// Supports GLM-5-Turbo, glm-5, glm-4.7 and other models
/// </summary>
public class ZaiAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _token;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string ZaiApiBase = "https://chat.z.ai/api";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public ZaiAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        _token = GetCredentialValue(account.Credentials, "Token") ?? GetCredentialValue(account.Credentials, "ApiKey") ?? "";
        
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
        
        SetupDefaultHeaders();
    }

    private static string? GetCredentialValue(Dictionary<string, string>? creds, string key)
    {
        if (creds == null) return null;
        // Try exact match first, then case-insensitive
        if (creds.TryGetValue(key, out var value)) return value;
        foreach (var kvp in creds)
        {
            if (kvp.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return kvp.Value;
        }
        return null;
    }

    private void SetupDefaultHeaders()
    {
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("*/*");
        _httpClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br, zstd");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8,en-GB;q=0.7,en-US;q=0.6");
        _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        _httpClient.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://chat.z.ai");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Chromium\";v=\"144\", \"Not(A:Brand\";v=\"8\", \"Google Chrome\";v=\"144\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        _httpClient.DefaultRequestHeaders.Add("X-FE-Version", "prod-fe-1.0.241");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/144.0.0.0 Safari/537.36");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            throw new Exception("Z.ai Access Token not configured, please add token in account settings");
        }

        if (TokenCache.TryGetValue(_token, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For Z.ai, the token is used directly
        var tokenInfo = new TokenInfo
        {
            AccessToken = _token,
            RefreshToken = _token,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
        };

        TokenCache[_token] = tokenInfo;
        return _token;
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
            // Generate session ID for Z.ai
            var sessionId = $"zai_{Guid.NewGuid():N}";
            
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

        // Convert messages to Z.ai format
        var zaiMessages = ConvertMessages(request.Messages);
        
        // Determine model mapping
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = mappedModel,
            messages = zaiMessages,
            stream = request.Stream,
            temperature = request.Temperature ?? 0.7,
            max_tokens = request.MaxTokens,
            enable_search = request.WebSearch ?? false
        };

        var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var endpoint = $"{ZaiApiBase}{_provider.ChatPath ?? "/v2/chat/completions"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var zaiMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                zaiMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                zaiMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(zaiMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Model mappings based on zaiConfig
        if (lowerModel.Contains("glm-5-turbo") || lowerModel.Contains("glmturbo"))
        {
            return "GLM-5-Turbo";
        }
        else if (lowerModel.Contains("glm-5") || lowerModel.Contains("glm5"))
        {
            return "glm-5";
        }
        else if (lowerModel.Contains("glm-4.7") || lowerModel.Contains("glm47"))
        {
            return "glm-4.7";
        }
        else if (lowerModel.Contains("glm-4.6v") || lowerModel.Contains("glm46v"))
        {
            return "glm-4.6v";
        }
        else if (lowerModel.Contains("glm-4.6") || lowerModel.Contains("glm46"))
        {
            return "glm-4.6v";
        }
        else if (lowerModel.Contains("glm-4.5v") || lowerModel.Contains("glm45v"))
        {
            return "glm-4.5v";
        }
        else if (lowerModel.Contains("glm-4.5-air") || lowerModel.Contains("glm45air"))
        {
            return "glm-4.5-air";
        }
        
        // Default to GLM-5-Turbo
        return "GLM-5-Turbo";
    }

    public async Task<bool> DeleteAllChatsAsync()
    {
        try
        {
            var token = await AcquireTokenAsync();
            SessionCache.Clear();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsZaiProvider(Provider provider)
    {
        return provider.Id == "zai" || provider.ApiEndpoint?.Contains("z.ai") == true;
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
}
