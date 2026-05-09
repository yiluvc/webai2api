using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Chat2API.Core;

/// <summary>
/// Account Status Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AccountStatus
{
    Active,
    Inactive,
    Expired,
    Error
}

/// <summary>
/// Provider Type Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProviderType
{
    Builtin,
    Custom
}

/// <summary>
/// Authentication Type Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AuthType
{
    OAuth,
    Token,
    Cookie,
    UserToken,
    RefreshToken,
    JWT,
    RealUserIDToken,
    TongyiSSOTicket
}

/// <summary>
/// Load Balance Strategy Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LoadBalanceStrategy
{
    RoundRobin,
    FillFirst,
    Failover
}

/// <summary>
/// Theme Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Theme
{
    Light,
    Dark,
    System
}

/// <summary>
/// Credential Field Configuration Interface
/// </summary>
public class CredentialField
{
    /// <summary>Field name</summary>
    public string Name { get; set; } = "";
    
    /// <summary>Field label (display name)</summary>
    public string Label { get; set; } = "";
    
    /// <summary>Field type</summary>
    public string Type { get; set; } = "text"; // text, password, textarea
    
    /// <summary>Whether required</summary>
    public bool Required { get; set; }
    
    /// <summary>Placeholder text</summary>
    public string? Placeholder { get; set; }
    
    /// <summary>Help text</summary>
    public string? HelpText { get; set; }
}

/// <summary>
/// Account Interface - Represents account configuration under a provider
/// </summary>
public class Account
{
    /// <summary>Account unique identifier</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    
    /// <summary>Provider ID</summary>
    public string ProviderId { get; set; } = "";
    
    /// <summary>Account name</summary>
    public string Name { get; set; } = "";
    
    /// <summary>Account email (optional)</summary>
    public string? Email { get; set; }
    
    /// <summary>Credential data (encrypted storage)</summary>
    public Dictionary<string, string> Credentials { get; set; } = new();
    
    /// <summary>Account status</summary>
    public AccountStatus Status { get; set; } = AccountStatus.Active;
    
    /// <summary>Last used time (timestamp)</summary>
    public long? LastUsed { get; set; }
    
    /// <summary>Created time (timestamp)</summary>
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    
    /// <summary>Updated time (timestamp)</summary>
    public long UpdatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    
    /// <summary>Error message (when status is error)</summary>
    public string? ErrorMessage { get; set; }
    
    /// <summary>Request count</summary>
    public int RequestCount { get; set; }
    
    /// <summary>Daily request limit</summary>
    public int? DailyLimit { get; set; }
    
    /// <summary>Today used count</summary>
    public int TodayUsed { get; set; }
}

/// <summary>
/// Provider Interface - Represents an API provider configuration
/// </summary>
public class Provider
{
    /// <summary>Provider unique identifier</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    
    /// <summary>Provider name</summary>
    public string Name { get; set; } = "";
    
    /// <summary>Provider type</summary>
    public ProviderType Type { get; set; }
    
    /// <summary>Authentication type</summary>
    public AuthType AuthType { get; set; }
    
    /// <summary>API endpoint address</summary>
    public string ApiEndpoint { get; set; } = "";
    
    /// <summary>Chat API path</summary>
    public string? ChatPath { get; set; }
    
    /// <summary>Default request headers</summary>
    public Dictionary<string, string> Headers { get; set; } = new();
    
    /// <summary>Whether enabled</summary>
    public bool Enabled { get; set; } = true;
    
    /// <summary>Created time (timestamp)</summary>
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    
    /// <summary>Updated time (timestamp)</summary>
    public long UpdatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    
    /// <summary>Provider description</summary>
    public string? Description { get; set; }
    
    /// <summary>Icon URL</summary>
    public string? Icon { get; set; }
    
    /// <summary>Supported model list</summary>
    public List<string>? SupportedModels { get; set; }
    
    /// <summary>Model name mapping</summary>
    public Dictionary<string, string>? ModelMappings { get; set; }
    
    /// <summary>Provider status</summary>
    public ProviderStatus? Status { get; set; }
    
    /// <summary>Last status check time</summary>
    public long? LastStatusCheck { get; set; }
}

/// <summary>
/// Built-in Provider Configuration Interface
/// </summary>
public class BuiltinProviderConfig : Provider
{
    /// <summary>Credential field configuration</summary>
    public List<CredentialField> CredentialFields { get; set; } = new();
    
    /// <summary>Token check endpoint</summary>
    public string? TokenCheckEndpoint { get; set; }
    
    /// <summary>Token check method</summary>
    public string? TokenCheckMethod { get; set; } // GET, POST
    
    /// <summary>Models list API endpoint for dynamic model fetching</summary>
    public string? ModelsApiEndpoint { get; set; }
    
    /// <summary>Additional headers for models API request</summary>
    public Dictionary<string, string>? ModelsApiHeaders { get; set; }
}
