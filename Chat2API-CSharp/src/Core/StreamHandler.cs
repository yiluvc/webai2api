using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Chat2API.Core;

/// <summary>
/// SSE Event for streaming responses
/// </summary>
public class SseEvent
{
    public string? Event { get; set; }
    public string Data { get; set; } = "";
    public string? Id { get; set; }
}

/// <summary>
/// Stream Handler - Base class for handling streaming responses
/// </summary>
public abstract class StreamHandler
{
    protected readonly string Model;
    protected readonly string SessionId;
    protected readonly long Created;
    protected string MessageId = "";
    protected bool IsFirstChunk = true;

    protected StreamHandler(string model, string sessionId)
    {
        Model = model;
        SessionId = sessionId;
        Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    /// <summary>
    /// Create a stream chunk in OpenAI SSE format
    /// </summary>
    protected string CreateChunk(object delta, string? finishReason = null)
    {
        var response = new
        {
            id = $"{SessionId}@{MessageId}",
            model = Model,
            @object = "chat.completion.chunk",
            choices = new[]
            {
                new
                {
                    index = 0,
                    delta,
                    finish_reason = (object?)finishReason ?? null
                }
            },
            created = Created
        };

        return $"data: {JsonSerializer.Serialize(response)}\n\n";
    }

    /// <summary>
    /// Create the final chunk with finish reason
    /// </summary>
    protected string CreateFinalChunk(string finishReason = "stop")
    {
        return CreateChunk(new { role = "assistant", content = (string?)null }, finishReason);
    }

    /// <summary>
    /// Create end-of-stream marker
    /// </summary>
    public static string CreateEndMarker()
    {
        return "data: [DONE]\n\n";
    }

    /// <summary>
    /// Process stream and yield SSE chunks
    /// </summary>
    public abstract IAsyncEnumerable<string> ProcessStreamAsync(
        Stream inputStream,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Generic Stream Handler - Passes through provider stream with minimal transformation
/// </summary>
public class GenericStreamHandler : StreamHandler
{
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public GenericStreamHandler(string model, string sessionId) 
        : base(model, sessionId)
    {
    }

    public override async IAsyncEnumerable<string> ProcessStreamAsync(
        Stream inputStream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(inputStream, Encoding.UTF8, leaveOpen: true);
        var buffer = new StringBuilder();

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line == null) break;

            // Skip empty lines
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Handle SSE format: data: {...}
            if (line.StartsWith("data: "))
            {
                var data = line.Substring(6).Trim();
                
                if (data == "[DONE]")
                {
                    yield return CreateEndMarker();
                    break;
                }

                try
                {
                    // Parse and transform if needed
                    using var doc = JsonDocument.Parse(data);
                    var transformed = TransformChunk(doc.RootElement);
                    yield return $"data: {JsonSerializer.Serialize(transformed, _jsonOptions)}\n\n";
                }
                catch (JsonException)
                {
                    // Pass through as-is if not valid JSON
                    yield return $"data: {data}\n\n";
                }
            }
            else if (line.StartsWith("{"))
            {
                // Direct JSON without SSE prefix
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var transformed = TransformChunk(doc.RootElement);
                    yield return $"data: {JsonSerializer.Serialize(transformed, _jsonOptions)}\n\n";
                }
                catch (JsonException)
                {
                    yield return $"data: {line}\n\n";
                }
            }
        }

        yield return CreateEndMarker();
    }

    /// <summary>
    /// Transform provider chunk to OpenAI format
    /// Override in derived classes for provider-specific transformations
    /// </summary>
    protected virtual object TransformChunk(JsonElement chunk)
    {
        // Default: pass through with minimal transformation
        return chunk;
    }
}

/// <summary>
/// DeepSeek Stream Handler - Transforms DeepSeek SSE to OpenAI format
/// </summary>
public class DeepSeekStreamHandler : GenericStreamHandler
{
    private int _accumulatedTokenUsage = 2;
    private bool _thinkingStarted = false;

    public DeepSeekStreamHandler(string model, string sessionId) 
        : base(model, sessionId)
    {
    }

    protected override object TransformChunk(JsonElement chunk)
    {
        // DeepSeek specific transformation logic
        // Extract content from DeepSeek format and convert to OpenAI format
        
        var result = new Dictionary<string, object>();
        
        // Copy relevant fields from DeepSeek response
        if (chunk.TryGetProperty("choices", out var choices))
        {
            var openaiChoices = new List<object>();
            
            foreach (var choice in choices.EnumerateArray())
            {
                var openaiChoice = new Dictionary<string, object?>();
                
                if (choice.TryGetProperty("delta", out var delta))
                {
                    var openaiDelta = new Dictionary<string, object?>();
                    
                    if (delta.TryGetProperty("content", out var content))
                        openaiDelta["content"] = content.GetString();
                    
                    if (delta.TryGetProperty("role", out var role))
                        openaiDelta["role"] = role.GetString();
                    
                    openaiChoice["delta"] = openaiDelta;
                }
                
                if (choice.TryGetProperty("finish_reason", out var finishReason))
                    openaiChoice["finish_reason"] = finishReason.GetString();
                else
                    openaiChoice["finish_reason"] = null;
                
                openaiChoice["index"] = choice.GetProperty("index").GetInt32();
                openaiChoices.Add(openaiChoice);
            }
            
            result["choices"] = openaiChoices;
        }
        
        // Add standard fields
        result["id"] = $"{SessionId}@{MessageId}";
        result["model"] = Model;
        result["object"] = "chat.completion.chunk";
        result["created"] = Created;
        
        return result;
    }
}

/// <summary>
/// Stream Response Writer - Writes SSE chunks to HTTP response
/// </summary>
public static class StreamResponseWriter
{
    public static async Task WriteSseResponseAsync(
        System.Web.HttpResponseBase httpResponse,
        IAsyncEnumerable<string> chunks,
        CancellationToken cancellationToken = default)
    {
        // Note: This is a simplified version - actual implementation depends on ASP.NET Core
        throw new NotImplementedException("Use ASP.NET Core specific implementation");
    }
}
