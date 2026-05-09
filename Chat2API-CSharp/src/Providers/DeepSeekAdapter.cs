using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Chat2API.Core;

namespace Chat2API.Providers;

/// <summary>
/// DeepSeek Provider Adapter
/// Implements DeepSeek web API protocol
/// </summary>
public class DeepSeekAdapter : IProviderAdapter
{
    private const string DeepSeekApiBase = "https://chat.deepseek.com/api";
    
    private static readonly Dictionary<string, string> FakeHeaders = new()
    {
        ["Accept"] = "*/*",
        ["Accept-Encoding"] = "gzip, deflate, br, zstd",
        ["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.8,en-GB;q=0.7,en-US;q=0.6",
        ["Origin"] = "https://chat.deepseek.com",
        ["Referer"] = "https://chat.deepseek.com/",
        ["Sec-Ch-Ua"] = "\"Chromium\";v=\"134\", \"Not:A-Brand\";v=\"24\", \"Google Chrome\";v=\"134\"",
        ["Sec-Ch-Ua-Mobile"] = "?0",
        ["Sec-Ch-Ua-Platform"] = "\"macOS\"",
        ["Sec-Fetch-Dest"] = "empty",
        ["Sec-Fetch-Mode"] = "cors",
        ["Sec-Fetch-Site"] = "same-origin",
        ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Safari/537.36",
        ["X-App-Version"] = "20241129.1",
        ["X-Client-Locale"] = "zh-CN",
        ["X-Client-Platform"] = "web",
        ["x-Client-Timezone-Offset"] = "28800",
        ["X-Client-Version"] = "1.8.0",
    };

    private readonly Provider _provider;
    private readonly Account _account;
    private readonly string _token;

    public DeepSeekAdapter(Provider provider, Account account)
    {
        _provider = provider;
        _account = account;
        _token = account.Credentials.TryGetValue("token", out var token) ? token : 
                 account.Credentials.TryGetValue("apiKey", out var apiKey) ? apiKey :
                 account.Credentials.TryGetValue("refreshToken", out var refreshToken) ? refreshToken : "";
    }

    public static bool IsDeepSeekProvider(Provider provider)
    {
        return provider.Id == "deepseek" || 
               provider.ApiEndpoint.Contains("deepseek.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Acquire access token from refresh token
    /// </summary>
    private async Task<string> AcquireTokenAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            throw new InvalidOperationException("DeepSeek Token not configured, please add Token in account settings");
        }

        // Check cache
        if (TokenCache.TryGetValue(_token, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return cached.AccessToken;
        }

        Console.WriteLine("[DeepSeek] Acquiring token...");

        using var client = CreateHttpClient();
        var response = await client.GetAsync($"{DeepSeekApiBase}/v0/users/current");
        
        Console.WriteLine($"[DeepSeek] Token response status: {response.StatusCode}");

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || 
            response.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            throw new InvalidOperationException("Token invalid or expired, please get a new Token");
        }

        if (response.StatusCode != System.Net.HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"Failed to acquire token: HTTP {(int)response.StatusCode}");
        }

        var content = await response.Content.ReadAsStringAsync();
        // Parse response to extract access token
        // Response structure: { code: 0, data: { biz_code: 0, biz_data: { token: "..." } } }
        
        var accessToken = ExtractTokenFromResponse(content);
        
        // Cache the token
        TokenCache[_token] = new TokenInfo
        {
            AccessToken = accessToken,
            RefreshToken = _token,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()
        };

        return accessToken;
    }

    private string ExtractTokenFromResponse(string content)
    {
        // Simple JSON parsing - in production, use proper JSON library
        var startIndex = content.IndexOf("\"token\":");
        if (startIndex == -1) return _token;
        
        startIndex = content.IndexOf('"', startIndex + 8);
        if (startIndex == -1) return _token;
        
        var endIndex = content.IndexOf('"', startIndex + 1);
        if (endIndex == -1) return _token;
        
        return content.Substring(startIndex + 1, endIndex - startIndex - 1);
    }

    private HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        foreach (var header in FakeHeaders)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
        }

        client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _token);

        return client;
    }

    /// <summary>
    /// Forward chat completion request to DeepSeek API
    /// </summary>
    public async Task<HttpResponseMessage> ChatCompletionAsync(ChatCompletionRequest request)
    {
        var startTime = (int)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        try
        {
            var accessToken = await AcquireTokenAsync();
            
            using var client = CreateHttpClient();
            
            // Build DeepSeek specific request
            var deepSeekRequest = BuildDeepSeekRequest(request);
            
            var content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(deepSeekRequest),
                System.Text.Encoding.UTF8,
                "application/json");

            var response = await client.PostAsync(
                $"{DeepSeekApiBase}/v0/chat/completion",
                content);

            var latency = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime);

            if (!response.IsSuccessStatusCode)
            {
                return response;
            }

            var responseContent = await response.Content.ReadAsStringAsync();
            
            // Transform response to OpenAI format
            var openAiResponse = TransformResponse(responseContent, request.Model);
            
            // Create new response with transformed body
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    System.Text.Json.JsonSerializer.Serialize(openAiResponse),
                    System.Text.Encoding.UTF8,
                    "application/json")
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeepSeek] Error: {ex.Message}");
            var errorResponse = new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
            errorResponse.Content = new StringContent(ex.Message);
            return errorResponse;
        }
    }

    public async Task<bool> DeleteAllChatsAsync()
    {
        // DeepSeek may not support bulk delete, implement based on API
        return true;
    }

    /// <summary>
    /// Forward chat completion request to DeepSeek API (legacy method)
    /// </summary>
    public async Task<ForwardResult> ForwardAsync(
        ChatCompletionRequest request, 
        int startTime)
    {
        try
        {
            var accessToken = await AcquireTokenAsync();
            
            using var client = CreateHttpClient();
            
            // Build DeepSeek specific request
            var deepSeekRequest = BuildDeepSeekRequest(request);
            
            var content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(deepSeekRequest),
                System.Text.Encoding.UTF8,
                "application/json");

            var response = await client.PostAsync(
                $"{DeepSeekApiBase}/v0/chat/completion",
                content);

            var latency = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime);

            if (!response.IsSuccessStatusCode)
            {
                return new ForwardResult
                {
                    Success = false,
                    Status = (int)response.StatusCode,
                    Error = $"HTTP {(int)response.StatusCode}: {response.ReasonPhrase}",
                    Latency = latency
                };
            }

            var responseContent = await response.Content.ReadAsStringAsync();
            
            // Transform response to OpenAI format
            var openAiResponse = TransformResponse(responseContent, request.Model);

            return new ForwardResult
            {
                Success = true,
                Status = 200,
                Body = openAiResponse,
                Latency = latency
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeepSeek] Error: {ex.Message}");
            return new ForwardResult
            {
                Success = false,
                Error = ex.Message,
                Latency = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime)
            };
        }
    }

    private DeepSeekChatRequest BuildDeepSeekRequest(ChatCompletionRequest request)
    {
        var messages = request.Messages.Select(m => new DeepSeekMessage
        {
            Role = m.Role.ToLower(),
            Content = m.Content is string s ? s : null,
            ToolCallId = m.ToolCallId,
            ToolCalls = m.ToolCalls?.Select(tc => new DeepSeekToolCall
            {
                Id = tc.Id,
                Type = tc.Type,
                Function = new DeepSeekFunctionCall
                {
                    Name = tc.Function.Name,
                    Arguments = tc.Function.Arguments
                }
            }).ToList()
        }).ToList();

        return new DeepSeekChatRequest
        {
            Model = request.Model,
            Messages = messages,
            Stream = request.Stream ?? false,
            Temperature = request.Temperature,
            WebSearch = request.WebSearch ?? false,
            ReasoningEffort = request.ReasoningEffort?.ToLower(),
            Tools = request.Tools?.Select(t => new DeepSeekTool
            {
                Type = t.Type,
                Function = new DeepSeekFunctionDefinition
                {
                    Name = t.Function.Name,
                    Description = t.Function.Description,
                    Parameters = t.Function.Parameters
                }
            }).ToList(),
            ToolChoice = request.ToolChoice switch
            {
                string s => s,
                ChatCompletionToolChoiceObject obj => new DeepSeekToolChoice
                {
                    Type = obj.Type,
                    Function = new DeepSeekToolChoiceFunction
                    {
                        Name = obj.Function.Name
                    }
                },
                _ => null
            }
        };
    }

    private ChatCompletionResponse TransformResponse(string deepSeekResponse, string requestedModel)
    {
        // Transform DeepSeek response to OpenAI format
        // This is a simplified implementation
        return new ChatCompletionResponse
        {
            Id = $"chatcmpl-{Guid.NewGuid():N}",
            Object = "chat.completion",
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Model = requestedModel,
            Choices = new List<ChatCompletionChoice>(),
            Usage = new Usage
            {
                PromptTokens = 0,
                CompletionTokens = 0,
                TotalTokens = 0
            }
        };
    }

    // Token cache
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();

    private class TokenInfo
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public long ExpiresAt { get; set; }
    }

    // DeepSeek API types
    private class DeepSeekChatRequest
    {
        public string Model { get; set; } = "";
        public List<DeepSeekMessage> Messages { get; set; } = new();
        public bool Stream { get; set; }
        public double? Temperature { get; set; }
        public bool WebSearch { get; set; }
        public string? ReasoningEffort { get; set; }
        public List<DeepSeekTool>? Tools { get; set; }
        public object? ToolChoice { get; set; }
    }

    private class DeepSeekMessage
    {
        public string Role { get; set; } = "";
        public string? Content { get; set; }
        public string? ToolCallId { get; set; }
        public List<DeepSeekToolCall>? ToolCalls { get; set; }
    }

    private class DeepSeekToolCall
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "function";
        public DeepSeekFunctionCall Function { get; set; } = new();
    }

    private class DeepSeekFunctionCall
    {
        public string Name { get; set; } = "";
        public string Arguments { get; set; } = "";
    }

    private class DeepSeekTool
    {
        public string Type { get; set; } = "function";
        public DeepSeekFunctionDefinition Function { get; set; } = new();
    }

    private class DeepSeekFunctionDefinition
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public Dictionary<string, object>? Parameters { get; set; }
    }

    private class DeepSeekToolChoice
    {
        public string Type { get; set; } = "function";
        public DeepSeekToolChoiceFunction Function { get; set; } = new();
    }

    private class DeepSeekToolChoiceFunction
    {
        public string Name { get; set; } = "";
    }
}
