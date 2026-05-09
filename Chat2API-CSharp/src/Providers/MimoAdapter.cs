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
/// Mimo (XiaomiMIMO) Adapter - Implements XiaomiMIMO web API protocol
/// Supports MiMo-V2.5-Pro, MiMo-V2.5, MiMo-V2-Flash models
/// </summary>
public class MimoAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _serviceToken;
    private readonly string _userId;
    private readonly string _phToken;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string MimoApiBase = "https://aistudio.xiaomimimo.com";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public MimoAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        
        var creds = account.Credentials;
        _serviceToken = GetCredentialValue(creds, "ServiceToken");
        _userId = GetCredentialValue(creds, "UserId");
        _phToken = GetCredentialValue(creds, "PhToken");
        
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
        
        SetupDefaultHeaders();
    }

    private static string GetCredentialValue(Dictionary<string, string>? creds, string key)
    {
        if (creds == null) return "";
        // Try exact match first, then case-insensitive
        if (creds.TryGetValue(key, out var value)) return value;
        foreach (var kvp in creds)
        {
            if (kvp.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return kvp.Value;
        }
        return "";
    }

    private void SetupDefaultHeaders()
    {
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("*/*");
        _httpClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br, zstd");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");
        _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        _httpClient.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://aistudio.xiaomimimo.com");
        _httpClient.DefaultRequestHeaders.Add("Referer", "https://aistudio.xiaomimimo.com/");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Chromium\";v=\"144\", \"Not(A:Brand\";v=\"8\", \"Google Chrome\";v=\"144\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        _httpClient.DefaultRequestHeaders.Add("X-Timezone", "Asia/Shanghai");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/144.0.0.0 Safari/537.36");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_serviceToken) || string.IsNullOrEmpty(_userId) || string.IsNullOrEmpty(_phToken))
        {
            throw new Exception("Mimo credentials not configured, please add service_token, user_id, and ph_token in account settings");
        }

        if (TokenCache.TryGetValue(_serviceToken, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For Mimo, tokens are used directly
        var tokenInfo = new TokenInfo
        {
            AccessToken = _serviceToken,
            RefreshToken = _serviceToken,
            UserId = _userId,
            PhToken = _phToken,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
        };

        TokenCache[_serviceToken] = tokenInfo;
        return _serviceToken;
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
            // Generate session ID for Mimo
            var sessionId = $"mimo_{Guid.NewGuid():N}";
            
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
        var tokenInfo = TokenCache.TryGetValue(token, out var info) ? info : null;

        // Convert messages to Mimo format
        var mimoMessages = ConvertMessages(request.Messages);
        
        // Determine model mapping
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            bot_id = "default", // Default bot ID, may need customization
            model = mappedModel,
            messages = mimoMessages,
            stream = request.Stream,
            temperature = request.Temperature ?? 0.7,
            max_tokens = request.MaxTokens,
            user_id = tokenInfo?.UserId,
            ph_token = tokenInfo?.PhToken
        };

        var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        // Add authentication headers
        _httpClient.DefaultRequestHeaders.Add("X-Service-Token", token);
        _httpClient.DefaultRequestHeaders.Add("X-User-Id", tokenInfo?.UserId ?? "");
        _httpClient.DefaultRequestHeaders.Add("X-PH-Token", tokenInfo?.PhToken ?? "");

        var endpoint = $"{MimoApiBase}{_provider.ChatPath ?? "/open-apis/bot/chat"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var mimoMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                mimoMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                mimoMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(mimoMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Model mappings based on mimoConfig
        if (lowerModel.Contains("mimo-v2.5-pro") || lowerModel.Contains("v2.5-pro"))
        {
            return "mimo-v2.5-pro";
        }
        else if (lowerModel.Contains("mimo-v2.5") || lowerModel.Contains("v2.5"))
        {
            return "mimo-v2.5";
        }
        else if (lowerModel.Contains("mimo-v2-flash") || lowerModel.Contains("v2-flash"))
        {
            return "mimo-v2-flash";
        }
        
        // Default to V2.5
        return "mimo-v2.5";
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

    public static bool IsMimoProvider(Provider provider)
    {
        return provider.Id == "mimo" || provider.ApiEndpoint?.Contains("xiaomimimo.com") == true;
    }

    public static void ClearSessionCache(string accountId)
    {
        SessionCache.Remove(accountId);
    }

    private class TokenInfo
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public string UserId { get; set; } = "";
        public string PhToken { get; set; } = "";
        public long ExpiresAt { get; set; }
    }

    private class SessionInfo
    {
        public string SessionId { get; set; } = "";
        public long CreatedAt { get; set; }
    }
}
