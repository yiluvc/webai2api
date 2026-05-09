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
/// Perplexity AI Adapter - Implements Perplexity web API protocol
/// Supports Auto, Turbo, PPLX-Pro, GPT-5, Gemini-2.5-Pro, Claude-Sonnet-4 and other models
/// </summary>
public class PerplexityAdapter : IProviderAdapter
{
    private readonly Provider _provider;
    private readonly Account _account;
    private readonly HttpClient _httpClient;
    private readonly string _sessionToken;
    
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();
    private static readonly Dictionary<string, SessionInfo> SessionCache = new();
    
    private const string PerplexityApiBase = "https://www.perplexity.ai";
    private const int TokenExpirySeconds = 3600;
    private const int SessionExpiryMs = 300000;

    public PerplexityAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        _sessionToken = GetCredentialValue(account.Credentials, "SessionToken") ?? GetCredentialValue(account.Credentials, "Token") ?? "";
        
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
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("text/event-stream");
        _httpClient.DefaultRequestHeaders.Add("Origin", "https://www.perplexity.ai");
        _httpClient.DefaultRequestHeaders.Add("Referer", "https://www.perplexity.ai/");
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Safari/537.36");
    }

    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_sessionToken))
        {
            throw new Exception("Perplexity Session Token not configured, please add session token in account settings");
        }

        if (TokenCache.TryGetValue(_sessionToken, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        // For Perplexity, the session token is used directly in cookies
        var tokenInfo = new TokenInfo
        {
            AccessToken = _sessionToken,
            RefreshToken = _sessionToken,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + TokenExpirySeconds
        };

        TokenCache[_sessionToken] = tokenInfo;
        return _sessionToken;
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
            // Generate session ID for Perplexity
            var sessionId = $"pplx_{Guid.NewGuid():N}";
            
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

        // Convert messages to Perplexity format
        var perplexityMessages = ConvertMessages(request.Messages);
        
        // Determine model mapping
        var mappedModel = ResolveModelMapping(request.Model);
        
        var payload = new
        {
            chat_session_id = sessionId,
            model = mappedModel,
            messages = perplexityMessages,
            stream = request.Stream,
            temperature = request.Temperature ?? 0.7,
            max_tokens = request.MaxTokens,
            search_enabled = request.WebSearch ?? true // Perplexity defaults to search enabled
        };

        var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        // Add session token as cookie
        _httpClient.DefaultRequestHeaders.Add("Cookie", $"__Secure-next-auth.session-token={token}");

        var endpoint = $"{PerplexityApiBase}{_provider.ChatPath ?? "/rest/sse/perplexity_ask"}";
        return await _httpClient.PostAsync(endpoint, content);
    }

    private List<object> ConvertMessages(List<Message> messages)
    {
        var result = new List<object>();
        
        foreach (var msg in messages)
        {
            var perplexityMsg = new Dictionary<string, object?>
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };
            
            if (!string.IsNullOrEmpty(msg.ToolCallId))
            {
                perplexityMsg["tool_call_id"] = msg.ToolCallId;
            }
            
            if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
            {
                perplexityMsg["tool_calls"] = msg.ToolCalls.ConvertAll(tc => new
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
            
            result.Add(perplexityMsg);
        }
        
        return result;
    }

    private string ResolveModelMapping(string model)
    {
        var lowerModel = model.ToLowerInvariant();
        
        // Model mappings based on perplexityConfig
        if (lowerModel.Contains("auto"))
        {
            return "auto";
        }
        else if (lowerModel.Contains("turbo"))
        {
            return "turbo";
        }
        else if (lowerModel.Contains("pplx-pro") || lowerModel.Contains("pro"))
        {
            return "pplx_pro";
        }
        else if (lowerModel.Contains("gpt-5") || lowerModel.Contains("gpt5"))
        {
            return "gpt5";
        }
        else if (lowerModel.Contains("gemini-2.5-pro") || lowerModel.Contains("gemini25pro"))
        {
            return "gemini25pro";
        }
        else if (lowerModel.Contains("claude-sonnet-4") || lowerModel.Contains("claude4sonnet"))
        {
            return "claude4sonnet";
        }
        else if (lowerModel.Contains("claude-opus-4") || lowerModel.Contains("claude4opus"))
        {
            return "claude4opus";
        }
        else if (lowerModel.Contains("nemotron"))
        {
            return "nemotron";
        }
        
        // Default to auto
        return "auto";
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

    public static bool IsPerplexityProvider(Provider provider)
    {
        return provider.Id == "perplexity" || provider.ApiEndpoint?.Contains("perplexity.ai") == true;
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
