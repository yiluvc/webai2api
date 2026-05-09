using System;
using System.IO;

namespace Chat2API.Core;

/// <summary>
/// Request Forward Result
/// </summary>
public class ForwardResult
{
    public bool Success { get; set; }
    public int? Status { get; set; }
    public Dictionary<string, string>? Headers { get; set; }
    public object? Body { get; set; }
    public Stream? Stream { get; set; }
    public bool SkipTransform { get; set; }
    public string? Error { get; set; }
    public int? Latency { get; set; }
    public string? ProviderSessionId { get; set; }
    public string? ParentMessageId { get; set; }
}

/// <summary>
/// Proxy Request Context
/// </summary>
public class ProxyContext
{
    public string RequestId { get; set; } = "";
    public string? ProviderId { get; set; }
    public string? AccountId { get; set; }
    public string Model { get; set; } = "";
    public string? ActualModel { get; set; }
    public long StartTime { get; set; }
    public bool IsStream { get; set; }
    public string? ClientIP { get; set; }
}

/// <summary>
/// SSE Event
/// </summary>
public class SSEEvent
{
    public string? Event { get; set; }
    public string Data { get; set; } = "";
    public string? Id { get; set; }
    public int? Retry { get; set; }
}

/// <summary>
/// Proxy Statistics
/// </summary>
public class ProxyStatistics
{
    public int TotalRequests { get; set; }
    public int SuccessRequests { get; set; }
    public int FailedRequests { get; set; }
    public double AvgLatency { get; set; }
    public int RequestsPerMinute { get; set; }
    public int ActiveConnections { get; set; }
    public Dictionary<string, int> ModelUsage { get; set; } = new();
    public Dictionary<string, int> ProviderUsage { get; set; } = new();
    public Dictionary<string, int> AccountUsage { get; set; } = new();
}
