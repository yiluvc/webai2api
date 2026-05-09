using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Chat2API.Core;

/// <summary>
/// OpenAI Message Format
/// </summary>
public class ChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = ""; // system, user, assistant, tool
    
    [JsonPropertyName("content")]
    public object? Content { get; set; } // string or List<ChatMessageContent> or null
    
    [JsonPropertyName("name")]
    public string? Name { get; set; }
    
    [JsonPropertyName("tool_call_id")]
    public string? ToolCallId { get; set; }
    
    [JsonPropertyName("tool_calls")]
    public List<ChatCompletionMessageToolCall>? ToolCalls { get; set; }
}

/// <summary>
/// Message Content (supports multimodal)
/// </summary>
public class ChatMessageContent
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = ""; // text, image_url
    
    [JsonPropertyName("text")]
    public string? Text { get; set; }
    
    [JsonPropertyName("image_url")]
    public ImageUrl? ImageUrl { get; set; }
}

/// <summary>
/// Image URL
/// </summary>
public class ImageUrl
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
    
    [JsonPropertyName("detail")]
    public string? Detail { get; set; } // auto, low, high
}

/// <summary>
/// Tool Call in Message
/// </summary>
public class ChatCompletionMessageToolCall
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";
    
    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";
    
    [JsonPropertyName("function")]
    public FunctionCall? Function { get; set; }
}

/// <summary>
/// Function Call
/// </summary>
public class FunctionCall
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
    
    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = "";
}

/// <summary>
/// Tool Definition for Function Calling (OpenAI compatible)
/// </summary>
public class ChatCompletionTool
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";
    
    [JsonPropertyName("function")]
    public FunctionDefinition? Function { get; set; }
}

/// <summary>
/// Function Definition
/// </summary>
public class FunctionDefinition
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
    
    [JsonPropertyName("description")]
    public string? Description { get; set; }
    
    [JsonPropertyName("parameters")]
    public JsonElement? Parameters { get; set; }
}

/// <summary>
/// Web Search Options
/// </summary>
public class WebSearchOptions
{
    [JsonPropertyName("search_context_size")]
    public string? SearchContextSize { get; set; } // low, medium, high
    
    [JsonPropertyName("user_location")]
    public UserLocation? UserLocation { get; set; }
}

/// <summary>
/// User Location
/// </summary>
public class UserLocation
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "approximate";
    
    [JsonPropertyName("approximate")]
    public ApproximateLocation? Approximate { get; set; }
}

/// <summary>
/// Approximate Location
/// </summary>
public class ApproximateLocation
{
    [JsonPropertyName("country")]
    public string? Country { get; set; }
    
    [JsonPropertyName("city")]
    public string? City { get; set; }
    
    [JsonPropertyName("region")]
    public string? Region { get; set; }
}

/// <summary>
/// Chat Completions Request
/// </summary>
public class ChatCompletionRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = "";
    
    [JsonPropertyName("originalModel")]
    public string? OriginalModel { get; set; }
    
    [JsonPropertyName("messages")]
    public List<ChatMessage> Messages { get; set; } = new();
    
    [JsonPropertyName("temperature")]
    public double? Temperature { get; set; }
    
    [JsonPropertyName("top_p")]
    public double? TopP { get; set; }
    
    [JsonPropertyName("n")]
    public int? N { get; set; }
    
    [JsonPropertyName("stream")]
    public bool? Stream { get; set; }
    
    [JsonPropertyName("stop")]
    public object? Stop { get; set; } // string or string[]
    
    [JsonPropertyName("max_tokens")]
    public int? MaxTokens { get; set; }
    
    [JsonPropertyName("presence_penalty")]
    public double? PresencePenalty { get; set; }
    
    [JsonPropertyName("frequency_penalty")]
    public double? FrequencyPenalty { get; set; }
    
    [JsonPropertyName("logit_bias")]
    public Dictionary<string, int>? LogitBias { get; set; }
    
    [JsonPropertyName("user")]
    public string? User { get; set; }
    
    [JsonPropertyName("web_search")]
    public bool? WebSearch { get; set; }
    
    [JsonPropertyName("web_search_options")]
    public WebSearchOptions? WebSearchOptions { get; set; }
    
    [JsonPropertyName("reasoning_effort")]
    public string? ReasoningEffort { get; set; } // low, medium, high
    
    [JsonPropertyName("reasoningEffort")]
    public string? ReasoningEffortCamel { get; set; } // camelCase for AI SDK
    
    [JsonPropertyName("deep_research")]
    public bool? DeepResearch { get; set; }
    
    [JsonPropertyName("tools")]
    public List<ChatCompletionTool>? Tools { get; set; }
    
    [JsonPropertyName("tool_choice")]
    public object? ToolChoice { get; set; } // string or object
    
    [JsonPropertyName("tool_format")]
    public string? ToolFormat { get; set; } // native, json, auto
}

/// <summary>
/// Tool Choice Object
/// </summary>
public class ChatCompletionToolChoiceObject
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";
    
    [JsonPropertyName("function")]
    public ToolChoiceFunction? Function { get; set; }
}

/// <summary>
/// Tool Choice Function
/// </summary>
public class ToolChoiceFunction
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

/// <summary>
/// Chat Completions Response
/// </summary>
public class ChatCompletionResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";
    
    [JsonPropertyName("object")]
    public string Object { get; set; } = "chat.completion";
    
    [JsonPropertyName("created")]
    public long Created { get; set; }
    
    [JsonPropertyName("model")]
    public string Model { get; set; } = "";
    
    [JsonPropertyName("choices")]
    public List<ChatCompletionChoice> Choices { get; set; } = new();
    
    [JsonPropertyName("usage")]
    public UsageInfo? Usage { get; set; }
}

/// <summary>
/// Chat Completions Choice
/// </summary>
public class ChatCompletionChoice
{
    [JsonPropertyName("index")]
    public int Index { get; set; }
    
    [JsonPropertyName("message")]
    public ResponseMessage? Message { get; set; }
    
    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
    
    [JsonPropertyName("delta")]
    public DeltaMessage? Delta { get; set; }
}

/// <summary>
/// Response Message
/// </summary>
public class ResponseMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "assistant";
    
    [JsonPropertyName("content")]
    public string? Content { get; set; }
    
    [JsonPropertyName("tool_calls")]
    public List<ChatCompletionMessageToolCall>? ToolCalls { get; set; }
}

/// <summary>
/// Delta Message (for streaming)
/// </summary>
public class DeltaMessage
{
    [JsonPropertyName("role")]
    public string? Role { get; set; }
    
    [JsonPropertyName("content")]
    public string? Content { get; set; }
    
    [JsonPropertyName("tool_calls")]
    public List<ChatCompletionMessageToolCall>? ToolCalls { get; set; }
}

/// <summary>
/// Usage Information
/// </summary>
public class UsageInfo
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; set; }
    
    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; set; }
    
    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; set; }
}

/// <summary>
/// Models Response
/// </summary>
public class ModelsResponse
{
    [JsonPropertyName("object")]
    public string Object { get; set; } = "list";
    
    [JsonPropertyName("data")]
    public List<ModelInfo> Data { get; set; } = new();
}

/// <summary>
/// Model Information
/// </summary>
public class ModelInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";
    
    [JsonPropertyName("object")]
    public string Object { get; set; } = "model";
    
    [JsonPropertyName("created")]
    public long Created { get; set; }
    
    [JsonPropertyName("owned_by")]
    public string OwnedBy { get; set; } = "chat2api";
}
