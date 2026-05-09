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
/// Qwen AI (International) Adapter - Implements chat.qwen.ai web API protocol
/// Supports Qwen3.6-Plus, Qwen3.5-Plus, Qwen3.5-Omni-Plus and other models
/// </summary>
public class QwenAiAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _token;
    private readonly string? _cookies;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string QwenAiApiBase = "https://chat.qwen.ai";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public QwenAiAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        
        var creds = account.Credentials;
        _token = GetCredentialValue(creds, "Token") ?? GetCredentialValue(creds, "ApiKey") ?? "";
        _cookies = GetCredentialValue(creds, "Cookies");
        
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
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _httpClient.DefaultRequestHeaders.Add("source", "web");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        
        // Add cookies if provided
        if (!string.IsNullOrEmpty(_cookies))
        {
            _httpClient.DefaultRequestHeaders.Add("Cookie", _cookies);
        }
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            throw new Exception("Qwen AI Auth Token not configured, please add token in account settings");
        }

        if (TokenCache.TryGetValue(_token, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For Qwen AI International, the token is used directly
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
            // Generate session ID for Qwen AI
            var sessionId = $"qwenai_{Guid.NewGuid():N}";
            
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

        // Convert messages to Qwen AI format
        var qwenAiMessages = ConvertMessages(request.Messages);
        
        // Determine model mapping
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = mappedModel,
            messages = qwenAiMessages,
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

        // Add authentication header
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var endpoint = $"{QwenAiApiBase}{_provider.ChatPath ?? "/api/v2/chat/completions"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var qwenAiMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                qwenAiMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                qwenAiMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(qwenAiMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Model mappings based on qwenAiConfig
        if (lowerModel.Contains("qwen3.6-plus-preview") || lowerModel.Contains("3.6-plus-preview"))
        {
            return "qwen3.6-plus-preview";
        }
        else if (lowerModel.Contains("qwen3.6-plus") || lowerModel.Contains("3.6-plus"))
        {
            return "qwen3.6-plus";
        }
        else if (lowerModel.Contains("qwen3.5-omni-plus") || lowerModel.Contains("3.5-omni-plus"))
        {
            return "qwen3.5-omni-plus";
        }
        else if (lowerModel.Contains("qwen3.5-flash") || lowerModel.Contains("3.5-flash"))
        {
            return "qwen3.5-flash";
        }
        else if (lowerModel.Contains("qwen3.5-max-preview") || lowerModel.Contains("3.5-max-preview"))
        {
            return "qwen3.5-max-2026-03-08";
        }
        else if (lowerModel.Contains("qwen3.5-397b") || lowerModel.Contains("397b"))
        {
            return "qwen3.5-397b-a17b";
        }
        else if (lowerModel.Contains("qwen3.5-122b") || lowerModel.Contains("122b"))
        {
            return "qwen3.5-122b-a10b";
        }
        else if (lowerModel.Contains("qwen3.5-omni-flash") || lowerModel.Contains("omni-flash"))
        {
            return "qwen3.5-omni-flash";
        }
        else if (lowerModel.Contains("qwen3.5-27b") || lowerModel.Contains("27b"))
        {
            return "qwen3.5-27b";
        }
        else if (lowerModel.Contains("qwen3.5-35b") || lowerModel.Contains("35b"))
        {
            return "qwen3.5-35b-a3b";
        }
        else if (lowerModel.Contains("qwen3-max") || lowerModel.Contains("qwen3 max"))
        {
            return "qwen3-max-2026-01-23";
        }
        else if (lowerModel.Contains("qwen3-235b") || lowerModel.Contains("235b"))
        {
            return "qwen-plus-2025-07-28";
        }
        else if (lowerModel.Contains("qwen3-coder") || lowerModel.Contains("coder"))
        {
            return "qwen3-coder-plus";
        }
        else if (lowerModel.Contains("qwen3-vl") || lowerModel.Contains("vl"))
        {
            return "qwen3-vl-plus";
        }
        else if (lowerModel.Contains("qwen3-omni-flash") || lowerModel.Contains("omni-flash"))
        {
            return "qwen3-omni-flash-2025-12-01";
        }
        else if (lowerModel.Contains("qwen2.5-max") || lowerModel.Contains("2.5-max"))
        {
            return "qwen-max-latest";
        }
        else if (lowerModel.Contains("qwen3.5-plus") || lowerModel.Contains("3.5-plus"))
        {
            return "qwen3.5-plus";
        }
        
        // Default to Qwen3.5-Plus
        return "qwen3.5-plus";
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

    public static bool IsQwenAiProvider(Provider provider)
    {
        return provider.Id == "qwen-ai" || provider.ApiEndpoint?.Contains("chat.qwen.ai") == true;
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
