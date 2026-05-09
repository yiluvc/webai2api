using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Chat2API.Core;

/// <summary>
/// Request Log Configuration
/// </summary>
public class RequestLogConfig
{
    public bool Enabled { get; set; } = true;
    public int MaxEntries { get; set; } = 200;
    public bool IncludeBodies { get; set; } = false;
    public int MaxBodyChars { get; set; } = 8000;
    public bool RedactSensitiveData { get; set; } = true;
}

/// <summary>
/// Session Configuration
/// </summary>
public class SessionConfig
{
    public int SessionTimeout { get; set; } = 30; // minutes
    public int MaxMessagesPerSession { get; set; } = 50;
    public bool DeleteAfterTimeout { get; set; } = false;
    public int MaxSessionsPerAccount { get; set; } = 3;
}

/// <summary>
/// Management API Configuration
/// </summary>
public class ManagementApiConfig
{
    public bool EnableManagementApi { get; set; } = false;
    public string ManagementApiSecret { get; set; } = "";
}

/// <summary>
/// Application Configuration
/// </summary>
public class AppConfig
{
    /// <summary>Proxy service port</summary>
    public int ProxyPort { get; set; } = 8080;
    
    /// <summary>Proxy service bind address</summary>
    public string ProxyHost { get; set; } = "127.0.0.1";
    
    /// <summary>Load balance strategy</summary>
    public LoadBalanceStrategy LoadBalanceStrategy { get; set; } = LoadBalanceStrategy.RoundRobin;
    
    /// <summary>UI theme</summary>
    public Theme Theme { get; set; } = Theme.System;
    
    /// <summary>Auto start on boot</summary>
    public bool AutoStart { get; set; } = false;
    
    /// <summary>Auto start proxy on launch</summary>
    public bool AutoStartProxy { get; set; } = false;
    
    /// <summary>Minimize to tray</summary>
    public bool MinimizeToTray { get; set; } = true;
    
    /// <summary>Log level</summary>
    public string LogLevel { get; set; } = "info"; // debug, info, warn, error
    
    /// <summary>Log retention days</summary>
    public int LogRetentionDays { get; set; } = 7;
    
    /// <summary>Request log configuration</summary>
    public RequestLogConfig RequestLogConfig { get; set; } = new();
    
    /// <summary>Request timeout (milliseconds)</summary>
    public int RequestTimeout { get; set; } = 60000;
    
    /// <summary>Retry count</summary>
    public int RetryCount { get; set; } = 3;
    
    /// <summary>Enable API Key authentication</summary>
    public bool EnableApiKey { get; set; } = false;
    
    /// <summary>API Keys list</summary>
    public List<ApiKeyInfo> ApiKeys { get; set; } = new();
    
    /// <summary>OAuth proxy mode</summary>
    public string OAuthProxyMode { get; set; } = "system";
    
    /// <summary>Session configuration</summary>
    public SessionConfig SessionConfig { get; set; } = new();
    
    /// <summary>Management API configuration</summary>
    public ManagementApiConfig ManagementApi { get; set; } = new();
}

/// <summary>
/// API Key Information
/// </summary>
public class ApiKeyInfo
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long? LastUsedAt { get; set; }
    public int UsageCount { get; set; }
}
