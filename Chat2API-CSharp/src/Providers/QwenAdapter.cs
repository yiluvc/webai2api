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
/// Qwen AI Adapter - Implements Qwen (通义千问) web API protocol
/// Supports Qwen3, Qwen3-Max, Qwen3-Plus and other models
/// </summary>
public class QwenAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _ticket;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string QwenApiBase = "https://chat2.qianwen.com";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public QwenAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        
        // Get ticket from credentials dictionary (key is case-insensitive)
        _ticket = "";
        if (account.Credentials != null)
        {
            // Try common key variations for ticket
            foreach (var key in new[] { "Ticket", "ticket", "TICKET" })
            {
                if (account.Credentials.TryGetValue(key, out var ticketValue) && !string.IsNullOrEmpty(ticketValue))
                {
                    _ticket = ticketValue;
                    break;
                }
            }
            
            // Fallback to Token if Ticket not found
            if (string.IsNullOrEmpty(_ticket))
            {
                foreach (var key in new[] { "Token", "token", "TOKEN" })
                {
                    if (account.Credentials.TryGetValue(key, out var tokenValue) && !string.IsNullOrEmpty(tokenValue))
                    {
                        _ticket = tokenValue;
                        break;
                    }
                }
            }
        }
        
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
        
        SetupDefaultHeaders();
    }

    private void SetupDefaultHeaders()
    {
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream, text/plain, */*");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://www.qianwen.com");
        _httpClient.DefaultRequestHeaders.Add("Referer", "https://www.qianwen.com/");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_ticket))
        {
            throw new Exception("Qwen SSO Ticket not configured, please add ticket in account settings");
        }

        if (TokenCache.TryGetValue(_ticket, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For Qwen, the ticket is used directly in headers
        var tokenInfo = new TokenInfo
        {
            AccessToken = _ticket,
            RefreshToken = _ticket,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
        };

        TokenCache[_ticket] = tokenInfo;
        return _ticket;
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
            // Generate session ID for Qwen
            var sessionId = $"qw_{Guid.NewGuid():N}";
            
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

        // Convert messages to Qwen format
        var qwenMessages = ConvertMessages(request.Messages);
        
        // Determine model mapping
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = mappedModel,
            messages = qwenMessages,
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

        // Add ticket header for authentication
        _httpClient.DefaultRequestHeaders.Add("X-Ticket", token);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var endpoint = $"{QwenApiBase}{_provider.ChatPath ?? "/api/v2/chat"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var qwenMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                qwenMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                qwenMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(qwenMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Model mappings based on qwenConfig
        if (lowerModel.Contains("qwen3-max-thinking") || lowerModel.Contains("qwen3-max"))
        {
            return "tongyi-qwen3-max-model-agent";
        }
        else if (lowerModel.Contains("qwen3-plus") || lowerModel.Contains("qwen3.5-plus"))
        {
            return lowerModel.Contains("3.5") ? "Qwen3.5-Plus" : "tongyi-qwen-plus-agent";
        }
        else if (lowerModel.Contains("qwen3-flash") || lowerModel.Contains("qwen3-coder"))
        {
            return lowerModel.Contains("coder") ? "qwen3-coder-plus" : "qwen3-flash";
        }
        else if (lowerModel.Contains("qwen3"))
        {
            return "tongyi-qwen3-max-model-agent";
        }
        
        // Default to Qwen3
        return "tongyi-qwen3-max-model-agent";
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

    public static bool IsQwenProvider(Provider provider)
    {
        return provider.Id == "qwen" || provider.ApiEndpoint?.Contains("qianwen.com") == true;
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
