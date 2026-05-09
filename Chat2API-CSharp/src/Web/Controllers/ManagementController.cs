using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Chat2API.Core;
using Chat2API.Middleware;
using Chat2API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Chat2API.Web.Controllers;

/// <summary>
/// Management API Controller - Provides RESTful endpoints for managing Chat2API
/// </summary>
[ApiController]
[Route("api/management")]
[Authorize]
public class ManagementController : ControllerBase
{
    private readonly StorageManager _storageManager;
    private readonly ProviderStatusChecker _statusChecker;
    private readonly IJwtAuthService _jwtAuthService;
    private readonly ILogger<ManagementController> _logger;

    public ManagementController(
        StorageManager storageManager,
        ProviderStatusChecker statusChecker,
        IJwtAuthService jwtAuthService,
        ILogger<ManagementController> logger)
    {
        _storageManager = storageManager;
        _statusChecker = statusChecker;
        _jwtAuthService = jwtAuthService;
        _logger = logger;
    }

    /// <summary>
    /// Login and get JWT token
    /// </summary>
    [HttpPost("auth/login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var config = await _storageManager.GetConfigAsync();

        // Simple authentication (in production, integrate with proper user store)
        if (string.IsNullOrEmpty(config.ApiKey))
        {
            // No API key set, allow any login
            var token = _jwtAuthService.GenerateToken(request.Username ?? "admin", new[] { "Admin" });
            return Ok(new LoginResponse { Token = token, ExpiresIn = 3600 });
        }

        // Validate against API key or admin users
        var isValid = false;
        
        if (!string.IsNullOrEmpty(request.ApiKey) && request.ApiKey == config.ApiKey)
        {
            isValid = true;
        }
        else if (config.RequireAdminAuth && !string.IsNullOrEmpty(request.Username))
        {
            isValid = config.AdminUsers?.Contains(request.Username, StringComparer.OrdinalIgnoreCase) == true;
        }

        if (!isValid)
        {
            return Unauthorized(new { error = "Invalid credentials" });
        }

        var roles = config.RequireAdminAuth ? new[] { "Admin" } : new[] { "User", "Admin" };
        var username = request.Username ?? "admin";
        var token = _jwtAuthService.GenerateToken(username, roles);

        _logger.LogInformation("User {Username} logged in successfully", username);

        return Ok(new LoginResponse 
        { 
            Token = token, 
            ExpiresIn = 3600,
            Username = username
        });
    }

    /// <summary>
    /// Logout (blacklist token)
    /// </summary>
    [HttpPost("auth/logout")]
    public ActionResult Logout()
    {
        var authHeader = Request.Headers["Authorization"].ToString();
        if (authHeader.StartsWith("Bearer "))
        {
            var token = authHeader.Substring("Bearer ".Length).Trim();
            _jwtAuthService.BlacklistToken(token, TimeSpan.FromHours(1));
        }

        return Ok(new { message = "Logged out successfully" });
    }

    /// <summary>
    /// Get current user info
    /// </summary>
    [HttpGet("auth/me")]
    public ActionResult<UserInfo> GetCurrentUser()
    {
        var username = User.FindFirst(ClaimTypes.Name)?.Value;
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();

        return Ok(new UserInfo
        {
            Username = username,
            Roles = roles,
            IsAdmin = roles.Contains("Admin")
        });
    }

    /// <summary>
    /// Get all providers
    /// </summary>
    [HttpGet("providers")]
    public ActionResult<IEnumerable<Provider>> GetProviders()
    {
        var providers = _storageManager.GetProviders();
        return Ok(providers);
    }

    /// <summary>
    /// Get provider by ID
    /// </summary>
    [HttpGet("providers/{id}")]
    public ActionResult<Provider> GetProvider(string id)
    {
        var provider = _storageManager.GetProviderById(id);
        if (provider == null)
        {
            return NotFound();
        }
        return Ok(provider);
    }

    /// <summary>
    /// Create new provider
    /// </summary>
    [HttpPost("providers")]
    public async Task<ActionResult<Provider>> CreateProvider([FromBody] Provider provider)
    {
        if (string.IsNullOrEmpty(provider.Id))
        {
            provider.Id = Guid.NewGuid().ToString("N")[..8];
        }

        provider.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        provider.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await _storageManager.SaveProviderAsync(provider);
        _logger.LogInformation("Created provider: {ProviderId}", provider.Id);

        return CreatedAtAction(nameof(GetProvider), new { id = provider.Id }, provider);
    }

    /// <summary>
    /// Update provider
    /// </summary>
    [HttpPut("providers/{id}")]
    public async Task<ActionResult> UpdateProvider(string id, [FromBody] Provider provider)
    {
        var existing = _storageManager.GetProviderById(id);
        if (existing == null)
        {
            return NotFound();
        }

        provider.Id = id;
        provider.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await _storageManager.UpdateProviderAsync(provider);
        _logger.LogInformation("Updated provider: {ProviderId}", id);

        return NoContent();
    }

    /// <summary>
    /// Delete provider
    /// </summary>
    [HttpDelete("providers/{id}")]
    public async Task<ActionResult> DeleteProvider(string id)
    {
        var existing = _storageManager.GetProviderById(id);
        if (existing == null)
        {
            return NotFound();
        }

        _storageManager.DeleteProvider(id);
        _logger.LogInformation("Deleted provider: {ProviderId}", id);

        return NoContent();
    }

    /// <summary>
    /// Get accounts for a provider
    /// </summary>
    [HttpGet("providers/{providerId}/accounts")]
    public ActionResult<IEnumerable<Account>> GetAccounts(string providerId)
    {
        var accounts = _storageManager.GetAccountsByProviderId(providerId, false);
        return Ok(accounts);
    }

    /// <summary>
    /// Create new account
    /// </summary>
    [HttpPost("providers/{providerId}/accounts")]
    public async Task<ActionResult<Account>> CreateAccount(string providerId, [FromBody] Account account)
    {
        var provider = _storageManager.GetProviderById(providerId);
        if (provider == null)
        {
            return NotFound();
        }

        if (string.IsNullOrEmpty(account.Id))
        {
            account.Id = Guid.NewGuid().ToString("N")[..8];
        }

        account.ProviderId = providerId;
        account.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        account.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await _storageManager.SaveAccountAsync(account);
        _logger.LogInformation("Created account: {AccountId} for provider: {ProviderId}", account.Id, providerId);

        return CreatedAtAction(nameof(GetAccount), new { providerId, id = account.Id }, account);
    }

    /// <summary>
    /// Get account by ID
    /// </summary>
    [HttpGet("providers/{providerId}/accounts/{id}")]
    public ActionResult<Account> GetAccount(string providerId, string id)
    {
        var account = _storageManager.GetAccountById(id);
        if (account == null || account.ProviderId != providerId)
        {
            return NotFound();
        }
        return Ok(account);
    }

    /// <summary>
    /// Update account
    /// </summary>
    [HttpPut("providers/{providerId}/accounts/{id}")]
    public async Task<ActionResult> UpdateAccount(string providerId, string id, [FromBody] Account account)
    {
        var existing = _storageManager.GetAccountById(id);
        if (existing == null || existing.ProviderId != providerId)
        {
            return NotFound();
        }

        account.Id = id;
        account.ProviderId = providerId;
        account.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await _storageManager.UpdateAccountAsync(account);
        _logger.LogInformation("Updated account: {AccountId}", id);

        return NoContent();
    }

    /// <summary>
    /// Delete account
    /// </summary>
    [HttpDelete("providers/{providerId}/accounts/{id}")]
    public async Task<ActionResult> DeleteAccount(string providerId, string id)
    {
        var account = _storageManager.GetAccountById(id);
        if (account == null || account.ProviderId != providerId)
        {
            return NotFound();
        }

        _storageManager.DeleteAccount(id);
        _logger.LogInformation("Deleted account: {AccountId}", id);

        return NoContent();
    }

    /// <summary>
    /// Check provider status
    /// </summary>
    [HttpGet("providers/{id}/status")]
    public async Task<ActionResult<ProviderStatusInfo>> CheckProviderStatus(string id)
    {
        var status = await _statusChecker.CheckProviderAsync(id);
        return Ok(status);
    }

    /// <summary>
    /// Get all providers status
    /// </summary>
    [HttpGet("status")]
    public async Task<ActionResult<IDictionary<string, ProviderStatusInfo>>> GetAllStatus()
    {
        var statuses = await _statusChecker.GetAllProvidersStatusAsync();
        return Ok(statuses);
    }

    /// <summary>
    /// Get current configuration
    /// </summary>
    [HttpGet("config")]
    public async Task<ActionResult<AppConfig>> GetConfig()
    {
        var config = await _storageManager.GetConfigAsync();
        return Ok(config);
    }

    /// <summary>
    /// Update configuration
    /// </summary>
    [HttpPut("config")]
    public async Task<ActionResult> UpdateConfig([FromBody] AppConfig config)
    {
        await _storageManager.SaveConfigAsync(config);
        _logger.LogInformation("Configuration updated");
        return NoContent();
    }

    /// <summary>
    /// Get recent request logs
    /// </summary>
    [HttpGet("logs")]
    public ActionResult<IEnumerable<RequestLog>> GetLogs([FromQuery] int limit = 50)
    {
        var logs = _storageManager.GetRecentLogs(limit);
        return Ok(logs);
    }

    /// <summary>
    /// Get statistics
    /// </summary>
    [HttpGet("stats")]
    public ActionResult<Statistics> GetStatistics()
    {
        var accounts = _storageManager.GetAllAccounts();
        var providers = _storageManager.GetProviders();

        var totalRequests = accounts.Sum(a => a.RequestCount);
        var todayRequests = accounts.Sum(a => a.TodayUsed);
        var failedRequests = accounts.Sum(a => a.FailureCount);
        var successRate = totalRequests > 0 
            ? (double)(totalRequests - failedRequests) / totalRequests * 100 
            : 0;

        return Ok(new Statistics
        {
            TotalProviders = providers.Count(),
            EnabledProviders = providers.Count(p => p.Enabled),
            TotalAccounts = accounts.Count(),
            ActiveAccounts = accounts.Count(a => a.TodayUsed > 0),
            TotalRequests = totalRequests,
            TodayRequests = todayRequests,
            FailedRequests = failedRequests,
            SuccessRate = Math.Round(successRate, 2)
        });
    }
}

public class LoginRequest
{
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? ApiKey { get; set; }
}

public class LoginResponse
{
    public string Token { get; set; } = "";
    public int ExpiresIn { get; set; }
    public string? Username { get; set; }
}

public class UserInfo
{
    public string? Username { get; set; }
    public string[] Roles { get; set; } = Array.Empty<string>();
    public bool IsAdmin { get; set; }
}

public class Statistics
{
    public int TotalProviders { get; set; }
    public int EnabledProviders { get; set; }
    public int TotalAccounts { get; set; }
    public int ActiveAccounts { get; set; }
    public long TotalRequests { get; set; }
    public long TodayRequests { get; set; }
    public long FailedRequests { get; set; }
    public double SuccessRate { get; set; }
}
