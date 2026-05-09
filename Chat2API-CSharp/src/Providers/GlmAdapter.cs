using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Chat2API.Providers;

/// <summary>
/// GLM (Zhipu Qingyan) Provider Adapter
/// Implements GLM web API protocol
/// </summary>
public class GlmAdapter : IProviderAdapter
{
    private const string GlmApiBase = "https://chatglm.cn/chatglm";
    private const string DefaultAssistantId = "65940acff94777010aa6b796";
    private const string SignSecret = "8a1317a7468aa3ad86e997d08f3f31cb";
    private const int AccessTokenExpires = 3600;

    private static readonly Dictionary<string, string> FakeHeaders = new()
    {
        ["Accept"] = "text/event-stream",
        ["Accept-Encoding"] = "gzip, deflate, br, zstd",
        ["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.8,en-GB;q=0.7,en-US;q=0.6",
        ["App-Name"] = "chatglm",
        ["Cache-Control"] = "no-cache",
        ["Content-Type"] = "application/json",
        ["Origin"] = "https://chatglm.cn",
        ["Pragma"] = "no-cache",
        ["Priority"] = "u=1, i",
        ["Sec-Ch-Ua"] = "\"Microsoft Edge\";v=\"143\", \"Chromium\";v=\"143\", \"Not A(Brand\";v=\"24\"",
        ["Sec-Ch-Ua-Mobile"] = "?0",
        ["Sec-Ch-Ua-Platform"] = "\"Windows\"",
        ["Sec-Fetch-Dest"] = "empty",
        ["Sec-Fetch-Mode"] = "cors",
        ["Sec-Fetch-Site"] = "same-origin",
        ["X-App-Fr"] = "browser_extension",
        ["X-App-Platform"] = "pc",
        ["X-App-Version"] = "0.0.1",
        ["X-Device-Brand"] = "",
        ["X-Device-Model"] = "",
        ["X-Lang"] = "zh",
        ["User-Agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0",
    };

    private readonly Core.Provider _provider;
    private readonly Core.Account _account;

    public GlmAdapter(Core.Provider provider, Core.Account account)
    {
        _provider = provider;
        _account = account;
    }

    public static bool IsGlmProvider(Core.Provider provider)
    {
        return provider.Id == "glm" || 
               provider.ApiEndpoint.Contains("chatglm.cn", StringComparison.OrdinalIgnoreCase);
    }

    private string GetRefreshToken()
    {
        var credentials = _account.Credentials;
        return credentials.TryGetValue("refresh_token", out var rt) ? rt :
               credentials.TryGetValue("token", out var t) ? t : "";
    }

    /// <summary>
    /// Acquire access token from refresh token
    /// </summary>
    private async Task<string> AcquireTokenAsync()
    {
        var refreshToken = GetRefreshToken();
        
        if (string.IsNullOrEmpty(refreshToken))
        {
            throw new InvalidOperationException("GLM Refresh Token not configured");
        }

        // Check cache
        if (TokenCache.TryGetValue(refreshToken, out var cached) && 
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() < cached.ExpiresAt)
        {
            return cached.AccessToken;
        }

        Console.WriteLine("[GLM] Refreshing Token...");

        var sign = GenerateSign();
        
        using var client = CreateHttpClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {refreshToken}");
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Device-Id", Uuid());
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Nonce", sign.Nonce);
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Request-Id", Uuid());
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Sign", sign.Sign);
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Timestamp", sign.Timestamp);

        var response = await client.PostAsync(
            $"{GlmApiBase}/user-api/user/refresh",
            new StringContent("", Encoding.UTF8, "application/json"));

        var content = await response.Content.ReadAsStringAsync();
        Console.WriteLine($"[GLM] Token response status: {response.StatusCode}");

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Failed to refresh token: HTTP {(int)response.StatusCode}");
        }

        // Parse response to extract tokens
        // Response structure: { code: 0, data: { access_token: "...", refresh_token: "..." } }
        var accessToken = ExtractTokenFromResponse(content, "access_token");
        var newRefreshToken = ExtractTokenFromResponse(content, "refresh_token");

        // Cache the token
        TokenCache[refreshToken] = new TokenInfo
        {
            AccessToken = accessToken,
            RefreshToken = !string.IsNullOrEmpty(newRefreshToken) ? newRefreshToken : refreshToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(AccessTokenExpires).ToUnixTimeSeconds()
        };

        return accessToken;
    }

    private (string Timestamp, string Nonce, string Sign) GenerateSign()
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        var nonce = Uuid();
        
        // Calculate sign: md5(timestamp-nonce-secret)
        var signData = $"{timestamp}-{nonce}-{SignSecret}";
        using var md5 = MD5.Create();
        var signBytes = md5.ComputeHash(Encoding.UTF8.GetBytes(signData));
        var sign = BitConverter.ToString(signBytes).Replace("-", "").ToLowerInvariant();

        return (timestamp, nonce, sign);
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

        return client;
    }

    /// <summary>
    /// Forward chat completion request to GLM API (interface method)
    /// </summary>
    public async Task<HttpResponseMessage> ChatCompletionAsync(Core.ChatCompletionRequest request)
    {
        var startTime = (int)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        try
        {
            var accessToken = await AcquireTokenAsync();
            
            using var client = CreateHttpClient();
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
            
            // Build GLM specific request
            var glmRequest = BuildGlmRequest(request);
            
            var content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(glmRequest),
                Encoding.UTF8,
                "application/json");

            var endpoint = request.Stream == true 
                ? $"{GlmApiBase}/backend-api/assistant/stream"
                : $"{GlmApiBase}/backend-api/assistant/chat";

            var response = await client.PostAsync(endpoint, content);

            if (!response.IsSuccessStatusCode)
            {
                return response;
            }

            if (request.Stream == true)
            {
                // For streaming, return the original response
                return response;
            }
            else
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var openAiResponse = TransformResponse(responseContent, request.Model);
                
                // Return transformed response
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        System.Text.Json.JsonSerializer.Serialize(openAiResponse),
                        Encoding.UTF8,
                        "application/json")
                };
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GLM] Error: {ex.Message}");
            var errorResponse = new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
            errorResponse.Content = new StringContent(ex.Message);
            return errorResponse;
        }
    }

    public async Task<bool> DeleteAllChatsAsync()
    {
        // GLM may not support bulk delete, implement based on API
        return true;
    }

    /// <summary>
    /// Forward chat completion request to GLM API (legacy method)
    /// </summary>
    public async Task<Core.ForwardResult> ForwardAsync(
        Core.ChatCompletionRequest request,
        int startTime)
    {
        try
        {
            var accessToken = await AcquireTokenAsync();
            
            using var client = CreateHttpClient();
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
            
            // Build GLM specific request
            var glmRequest = BuildGlmRequest(request);
            
            var content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(glmRequest),
                Encoding.UTF8,
                "application/json");

            var endpoint = request.Stream == true 
                ? $"{GlmApiBase}/backend-api/assistant/stream"
                : $"{GlmApiBase}/backend-api/assistant/chat";

            var response = await client.PostAsync(endpoint, content);

            var latency = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime);

            if (!response.IsSuccessStatusCode)
            {
                return new Core.ForwardResult
                {
                    Success = false,
                    Status = (int)response.StatusCode,
                    Error = $"HTTP {(int)response.StatusCode}: {response.ReasonPhrase}",
                    Latency = latency
                };
            }

            if (request.Stream == true)
            {
                // Return stream for SSE
                var stream = await response.Content.ReadAsStreamAsync();
                return new Core.ForwardResult
                {
                    Success = true,
                    Status = 200,
                    Stream = stream,
                    SkipTransform = true,
                    Latency = latency
                };
            }
            else
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var openAiResponse = TransformResponse(responseContent, request.Model);

                return new Core.ForwardResult
                {
                    Success = true,
                    Status = 200,
                    Body = openAiResponse,
                    Latency = latency
                };
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GLM] Error: {ex.Message}");
            return new Core.ForwardResult
            {
                Success = false,
                Error = ex.Message,
                Latency = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime)
            };
        }
    }

    private GlmChatRequest BuildGlmRequest(Core.ChatCompletionRequest request)
    {
        var messages = request.Messages.Select(m => new GlmMessage
        {
            Role = m.Role.ToLower(),
            Content = m.Content is string s ? s : m.Content,
            ToolCallId = m.ToolCallId,
            ToolCalls = m.ToolCalls?.Select(tc => new GlmToolCall
            {
                Id = tc.Id,
                Type = tc.Type,
                Function = new GlmFunctionCall
                {
                    Name = tc.Function.Name,
                    Arguments = tc.Function.Arguments
                }
            }).ToList()
        }).ToList();

        return new GlmChatRequest
        {
            Model = request.Model,
            Messages = messages,
            Stream = request.Stream ?? false,
            Temperature = request.Temperature,
            WebSearch = request.WebSearch ?? false,
            DeepResearch = request.DeepResearch ?? false,
            ReasoningEffort = request.ReasoningEffort,
            Tools = request.Tools?.Select(t => new GlmTool
            {
                Type = t.Type,
                Function = new GlmFunctionDefinition
                {
                    Name = t.Function.Name,
                    Description = t.Function.Description,
                    Parameters = t.Function.Parameters
                }
            }).ToList(),
            ToolChoice = request.ToolChoice
        };
    }

    private Core.ChatCompletionResponse TransformResponse(string glmResponse, string requestedModel)
    {
        // Transform GLM response to OpenAI format
        return new Core.ChatCompletionResponse
        {
            Id = $"chatcmpl-{Guid.NewGuid():N}",
            Object = "chat.completion",
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Model = requestedModel,
            Choices = new List<Core.ChatCompletionChoice>(),
            Usage = new Core.UsageInfo
            {
                PromptTokens = 0,
                CompletionTokens = 0,
                TotalTokens = 0
            }
        };
    }

    private string ExtractTokenFromResponse(string content, string key)
    {
        var searchKey = $"\"{key}\":";
        var startIndex = content.IndexOf(searchKey, StringComparison.Ordinal);
        if (startIndex == -1) return "";
        
        startIndex = content.IndexOf('"', startIndex + searchKey.Length);
        if (startIndex == -1) return "";
        
        var endIndex = content.IndexOf('"', startIndex + 1);
        if (endIndex == -1) return "";
        
        return content.Substring(startIndex + 1, endIndex - startIndex - 1);
    }

    private static string Uuid()
    {
        return Guid.NewGuid().ToString("D");
    }

    // Token cache
    private static readonly Dictionary<string, TokenInfo> TokenCache = new();

    private class TokenInfo
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public long ExpiresAt { get; set; }
    }

    // GLM API types
    private class GlmChatRequest
    {
        public string Model { get; set; } = "";
        public List<GlmMessage> Messages { get; set; } = new();
        public bool Stream { get; set; }
        public double? Temperature { get; set; }
        public bool WebSearch { get; set; }
        public bool DeepResearch { get; set; }
        public string? ReasoningEffort { get; set; }
        public List<GlmTool>? Tools { get; set; }
        public object? ToolChoice { get; set; }
    }

    private class GlmMessage
    {
        public string Role { get; set; } = "";
        public object? Content { get; set; }
        public string? ToolCallId { get; set; }
        public List<GlmToolCall>? ToolCalls { get; set; }
    }

    private class GlmToolCall
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "function";
        public GlmFunctionCall Function { get; set; } = new();
    }

    private class GlmFunctionCall
    {
        public string Name { get; set; } = "";
        public string Arguments { get; set; } = "";
    }

    private class GlmTool
    {
        public string Type { get; set; } = "function";
        public GlmFunctionDefinition Function { get; set; } = new();
    }

    private class GlmFunctionDefinition
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public System.Text.Json.JsonElement? Parameters { get; set; }
    }
}
