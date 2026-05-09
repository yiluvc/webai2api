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
/// MiniMax Adapter - Implements MiniMax Agent web API protocol
/// Supports MiniMax-M2.5 and MiniMax-M2.7 models with MCP multi-agent collaboration
/// </summary>
public class MiniMaxAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _token;
    private readonly string? _realUserId;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string MiniMaxApiBase = "https://agent.minimaxi.com";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public MiniMaxAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        
        var creds = account.Credentials;
        _token = GetCredentialValue(creds, "Token") ?? GetCredentialValue(creds, "ApiKey") ?? "";
        _realUserId = GetCredentialValue(creds, "RealUserId");
        
        // Parse token format: "realUserID+JWTtoken"
        if (_token.Contains("+"))
        {
            var parts = _token.Split('+', 2);
            if (parts.Length == 2)
            {
                _realUserId = parts[0];
                _token = parts[1];
            }
        }
        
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
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
        _httpClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br, zstd");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9");
        _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        _httpClient.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://agent.minimaxi.com");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Not:A-Brand\";v=\"99\", \"Google Chrome\";v=\"145\", \"Chromium\";v=\"145\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
        _httpClient.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"macOS\"");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
        _httpClient.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            throw new Exception("MiniMax JWT Token not configured, please add token in account settings");
        }

        if (TokenCache.TryGetValue(_token, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For MiniMax, extract user ID from JWT if not provided
        var userId = _realUserId ?? ExtractUserIdFromJwt(_token);
        
        var tokenInfo = new TokenInfo
        {
            AccessToken = _token,
            RefreshToken = _token,
            UserId = userId,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
        };

        TokenCache[_token] = tokenInfo;
        return _token;
    }

    private string? ExtractUserIdFromJwt(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length >= 2)
            {
                var payload = parts[1];
                // Add padding if needed
                while (payload.Length % 4 != 0)
                {
                    payload += "=";
                }
                payload = payload.Replace("-", "+").Replace("_", "/");
                var jsonBytes = Convert.FromBase64String(payload);
                var json = Encoding.UTF8.GetString(jsonBytes);
                using var doc = JsonDocument.Parse(json);
                
                if (doc.RootElement.TryGetProperty("user_id", out var userIdElem))
                {
                    return userIdElem.GetString();
                }
            }
        }
        catch
        {
            // Ignore JWT parsing errors
        }
        return null;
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
            // Generate session ID for MiniMax
            var sessionId = $"mmx_{Guid.NewGuid():N}";
            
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
        var userId = TokenCache.TryGetValue(token, out var info) ? info.UserId : null;

        // Convert messages to MiniMax format
        var minimaxMessages = ConvertMessages(request.Messages);
        
        // Determine model
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = mappedModel,
            messages = minimaxMessages,
            stream = request.Stream,
            temperature = request.Temperature ?? 0.7,
            max_tokens = request.MaxTokens,
            user_id = userId
        };

        var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var endpoint = $"{MiniMaxApiBase}{_provider.ChatPath ?? "/matrix/api/v1/chat/send_msg"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var minimaxMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                minimaxMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                minimaxMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(minimaxMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        if (lowerModel.Contains("m2.7") || lowerModel.Contains("minimax-m2.7"))
        {
            return "MiniMax-M2.7";
        }
        else if (lowerModel.Contains("m2.5") || lowerModel.Contains("minimax-m2.5"))
        {
            return "MiniMax-M2.5";
        }
        
        // Default to M2.7
        return "MiniMax-M2.7";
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

    public static bool IsMiniMaxProvider(Provider provider)
    {
        return provider.Id == "minimax" || provider.ApiEndpoint?.Contains("minimaxi.com") == true;
    }

    public static void ClearSessionCache(string accountId)
    {
        SessionCache.Remove(accountId);
    }

    private class TokenInfo
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public string? UserId { get; set; }
        public long ExpiresAt { get; set; }
    }

    private class SessionInfo
    {
        public string SessionId { get; set; } = "";
        public long CreatedAt { get; set; }
    }
}
