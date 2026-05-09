using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Chat2API.Services;

/// <summary>
/// Provider Status Checker - Monitors health and performance of AI providers
/// </summary>
public interface IProviderStatusChecker
{
    Task<ProviderStatusInfo> GetProviderStatusAsync(string providerId);
    Task<ProviderStatusInfo> CheckProviderAsync(string providerId);
    Task<IDictionary<string, ProviderStatusInfo>> GetAllProvidersStatusAsync();
    Task StartPeriodicChecksAsync(CancellationToken cancellationToken = default);
}

public class ProviderStatusInfo
{
    public string ProviderId { get; set; } = "";
    public string ProviderName { get; set; } = "";
    public bool IsHealthy { get; set; }
    public bool IsDegraded { get; set; }
    public int TotalAccounts { get; set; }
    public int HealthyAccounts { get; set; }
    public int UnhealthyAccounts { get; set; }
    public double AverageResponseTime { get; set; }
    public DateTime? LastCheck { get; set; }
    public string? LastError { get; set; }
    public Dictionary<string, AccountStatusInfo> AccountStatuses { get; set; } = new();
}

public class AccountStatusInfo
{
    public string AccountId { get; set; } = "";
    public string AccountName { get; set; } = "";
    public bool IsHealthy { get; set; }
    public double ResponseTime { get; set; }
    public string? LastError { get; set; }
    public DateTime? LastChecked { get; set; }
}

public class ProviderStatusChecker : IProviderStatusChecker
{
    private readonly StorageManager _storageManager;
    private readonly HttpClient _httpClient;
    private readonly ILogger<ProviderStatusChecker>? _logger;
    private static readonly ConcurrentDictionary<string, ProviderStatusInfo> _statusCache = new();
    private static readonly SemaphoreSlim _checkSemaphore = new(10, 10); // Max 10 concurrent checks

    private TimeSpan _checkInterval = TimeSpan.FromMinutes(5);
    private bool _isRunning;

    public ProviderStatusChecker(
        StorageManager storageManager,
        IHttpClientFactory httpClientFactory,
        ILogger<ProviderStatusChecker>? logger = null)
    {
        _storageManager = storageManager;
        _httpClient = httpClientFactory.CreateClient("StatusChecker");
        _httpClient.Timeout = TimeSpan.FromSeconds(10);
        _logger = logger;
    }

    public async Task<ProviderStatusInfo> GetProviderStatusAsync(string providerId)
    {
        if (_statusCache.TryGetValue(providerId, out var cached))
        {
            return cached;
        }

        return await CheckProviderAsync(providerId);
    }

    public async Task<ProviderStatusInfo> CheckProviderAsync(string providerId)
    {
        await _checkSemaphore.WaitAsync();
        try
        {
            var provider = _storageManager.GetProviderById(providerId)
                ?? throw new InvalidOperationException($"Provider not found: {providerId}");

            var accounts = _storageManager.GetAccountsByProviderId(providerId, true);
            
            var status = new ProviderStatusInfo
            {
                ProviderId = provider.Id,
                ProviderName = provider.Name,
                TotalAccounts = accounts.Count,
                LastCheck = DateTime.UtcNow
            };

            if (accounts.Count == 0)
            {
                status.IsHealthy = false;
                status.LastError = "No active accounts configured";
                _statusCache[providerId] = status;
                return status;
            }

            var checkTasks = accounts.Select(async account => 
                await CheckAccountHealthAsync(provider, account));
            
            var accountResults = await Task.WhenAll(checkTasks);

            var healthyAccounts = accountResults.Count(r => r.IsHealthy);
            status.HealthyAccounts = healthyAccounts;
            status.UnhealthyAccounts = accounts.Count - healthyAccounts;
            status.AccountStatuses = accountResults.ToDictionary(r => r.AccountId, r => r);

            // Calculate average response time
            var responseTimes = accountResults.Where(r => r.ResponseTime > 0).Select(r => r.ResponseTime);
            if (responseTimes.Any())
            {
                status.AverageResponseTime = responseTimes.Average();
            }

            // Determine overall health
            var healthRatio = (double)healthyAccounts / accounts.Count;
            status.IsHealthy = healthRatio >= 0.8;
            status.IsDegraded = healthRatio >= 0.5 && !status.IsHealthy;

            if (!status.IsHealthy && !status.IsDegraded)
            {
                status.LastError = $"Only {healthyAccounts}/{accounts.Count} accounts are healthy";
            }

            _statusCache[providerId] = status;
            _logger?.LogInformation(
                "Provider {ProviderId} status: {Status} ({Healthy}/{Total} accounts)",
                providerId,
                status.IsHealthy ? "Healthy" : (status.IsDegraded ? "Degraded" : "Unhealthy"),
                healthyAccounts,
                accounts.Count);

            return status;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to check provider status: {ProviderId}", providerId);
            
            if (_statusCache.TryGetValue(providerId, out var existing))
            {
                existing.LastError = ex.Message;
                existing.IsHealthy = false;
                existing.IsDegraded = false;
                return existing;
            }

            return new ProviderStatusInfo
            {
                ProviderId = providerId,
                ProviderName = providerId,
                IsHealthy = false,
                LastError = ex.Message,
                LastCheck = DateTime.UtcNow
            };
        }
        finally
        {
            _checkSemaphore.Release();
        }
    }

    private async Task<AccountStatusInfo> CheckAccountHealthAsync(
        Core.Provider provider,
        Core.Account account)
    {
        var result = new AccountStatusInfo
        {
            AccountId = account.Id,
            AccountName = account.Name,
            LastChecked = DateTime.UtcNow
        };

        try
        {
            var stopwatch = Stopwatch.StartNew();

            // Build test request based on auth type
            var request = new HttpRequestMessage(HttpMethod.Get, $"{provider.ApiEndpoint}/models");
            
            switch (provider.AuthType)
            {
                case Core.AuthType.Token:
                case Core.AuthType.UserToken:
                    var token = account.Credentials.GetValueOrDefault("token", "");
                    if (!string.IsNullOrEmpty(token))
                    {
                        request.Headers.Add("Authorization", $"Bearer {token}");
                    }
                    break;
                case Core.AuthType.JWT:
                    var jwt = account.Credentials.GetValueOrDefault("jwt", "");
                    if (!string.IsNullOrEmpty(jwt))
                    {
                        request.Headers.Add("Authorization", $"Bearer {jwt}");
                    }
                    break;
                case Core.AuthType.Cookie:
                    var cookie = account.Credentials.GetValueOrDefault("cookie", "");
                    if (!string.IsNullOrEmpty(cookie))
                    {
                        request.Headers.Add("Cookie", cookie);
                    }
                    break;
            }

            var response = await _httpClient.SendAsync(request);
            stopwatch.Stop();

            result.ResponseTime = stopwatch.ElapsedMilliseconds;
            result.IsHealthy = response.IsSuccessStatusCode;

            if (!result.IsHealthy)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                result.LastError = $"{response.StatusCode}: {errorContent}";
                
                // Mark account as failed in load balancer
                // Note: This would need access to LoadBalancer, consider event-based approach
            }
        }
        catch (Exception ex)
        {
            result.IsHealthy = false;
            result.LastError = ex.Message;
            _logger?.LogWarning(ex, "Health check failed for account {AccountId}", account.Id);
        }

        return result;
    }

    public async Task<IDictionary<string, ProviderStatusInfo>> GetAllProvidersStatusAsync()
    {
        var providers = _storageManager.GetProviders();
        var tasks = providers.Select(p => CheckProviderAsync(p.Id));
        var results = await Task.WhenAll(tasks);
        
        return results.ToDictionary(r => r.ProviderId, r => r);
    }

    public async Task StartPeriodicChecksAsync(CancellationToken cancellationToken = default)
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        _logger?.LogInformation("Starting periodic provider status checks every {_Interval} minutes", _checkInterval.TotalMinutes);

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(_checkInterval, cancellationToken);
                
                try
                {
                    await GetAllProvidersStatusAsync();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Periodic status check failed");
                }
            }
        }
        finally
        {
            _isRunning = false;
        }
    }

    public void SetCheckInterval(TimeSpan interval)
    {
        _checkInterval = interval;
    }
}
