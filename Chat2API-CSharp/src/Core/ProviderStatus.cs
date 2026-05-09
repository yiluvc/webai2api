using System;

namespace Chat2API.Core;

/// <summary>
/// Provider Status Enum
/// </summary>
public enum ProviderStatusType
{
    Unknown,
    Running,
    Stopped,
    Error
}

/// <summary>
/// Provider Status Information
/// </summary>
public class ProviderStatus
{
    public string ProviderId { get; set; } = "";
    public string ProviderName { get; set; } = "";
    public bool IsEnabled { get; set; }
    public bool IsAvailable { get; set; }
    public string? ErrorMessage { get; set; }
    public long? LastCheckTime { get; set; }
    public int AccountCount { get; set; }
    public int ActiveAccountCount { get; set; }
}

/// <summary>
/// Running Status
/// </summary>
public class RunningStatus
{
    public bool IsRunning { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public long StartTime { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Statistics Information
/// </summary>
public class StatisticsInfo
{
    public long TotalRequests { get; set; }
    public long SuccessRequests { get; set; }
    public long FailedRequests { get; set; }
    public double AverageLatency { get; set; }
    public long TotalLatency { get; set; }
    public long Uptime { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
}
