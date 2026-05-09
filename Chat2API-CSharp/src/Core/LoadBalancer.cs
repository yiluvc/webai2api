using System;
using System.Collections.Generic;
using System.Linq;

namespace Chat2API.Core;

/// <summary>
/// Account Selection Result
/// </summary>
public class AccountSelection
{
    public Account Account { get; set; } = null!;
    public Provider Provider { get; set; } = null!;
    public string ActualModel { get; set; } = "";
}

/// <summary>
/// Load Balancer - Implements Round Robin, Fill First, and Failover strategies
/// </summary>
public class LoadBalancer
{
    private readonly StorageManager _storageManager;
    private readonly Dictionary<string, int> _roundRobinIndex = new();
    private readonly Dictionary<string, FailureInfo> _failedAccounts = new();
    
    private const int FailThreshold = 3;
    private const int RecoveryTimeMs = 60000; // 1 minute
    
    private class FailureInfo
    {
        public int Count { get; set; }
        public long LastFailTime { get; set; }
    }
    
    public LoadBalancer(StorageManager storageManager)
    {
        _storageManager = storageManager;
    }
    
    /// <summary>
    /// Mark account as failed
    /// </summary>
    public void MarkAccountFailed(string accountId)
    {
        if (!_failedAccounts.TryGetValue(accountId, out var current))
        {
            current = new FailureInfo();
            _failedAccounts[accountId] = current;
        }
        
        current.Count++;
        current.LastFailTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
    
    /// <summary>
    /// Clear account failure status
    /// </summary>
    public void ClearAccountFailure(string accountId)
    {
        _failedAccounts.Remove(accountId);
    }
    
    /// <summary>
    /// Check if account is in failure state
    /// </summary>
    private bool IsAccountInFailure(string accountId)
    {
        if (!_failedAccounts.TryGetValue(accountId, out var failure))
            return false;
        
        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - failure.LastFailTime > RecoveryTimeMs)
        {
            _failedAccounts.Remove(accountId);
            return false;
        }
        
        return failure.Count >= FailThreshold;
    }
    
    /// <summary>
    /// Select account based on load balance strategy
    /// </summary>
    public AccountSelection? SelectAccount(
        string model,
        LoadBalanceStrategy strategy = LoadBalanceStrategy.RoundRobin,
        string? preferredProviderId = null,
        string? preferredAccountId = null)
    {
        var candidates = GetAvailableAccounts(model, preferredProviderId, strategy == LoadBalanceStrategy.Failover);
        
        if (candidates.Count == 0)
            return null;
        
        // Try preferred account first
        if (!string.IsNullOrEmpty(preferredAccountId))
        {
            var preferred = candidates.FirstOrDefault(c => c.Account.Id == preferredAccountId);
            if (preferred != null && !IsAccountInFailure(preferredAccountId))
                return preferred;
        }
        
        return strategy switch
        {
            LoadBalanceStrategy.FillFirst => SelectFillFirst(candidates),
            LoadBalanceStrategy.Failover => SelectFailover(candidates),
            _ => SelectRoundRobin(candidates, model)
        };
    }
    
    /// <summary>
    /// Get available accounts list
    /// </summary>
    private List<AccountSelection> GetAvailableAccounts(
        string model,
        string? preferredProviderId = null,
        bool excludeFailed = false)
    {
        var providers = _storageManager.GetProviders().Where(p => p.Enabled).ToList();
        var candidates = new List<AccountSelection>();
        
        foreach (var provider in providers)
        {
            if (!string.IsNullOrEmpty(preferredProviderId) && provider.Id != preferredProviderId)
                continue;
            
            if (!ProviderSupportsModel(provider, model))
                continue;
            
            var accounts = _storageManager.GetAccountsByProviderId(provider.Id, true)
                .Where(account => IsAccountAvailable(account))
                .Where(account => !excludeFailed || !IsAccountInFailure(account.Id))
                .ToList();
            
            foreach (var account in accounts)
            {
                candidates.Add(new AccountSelection
                {
                    Account = account,
                    Provider = provider,
                    ActualModel = MapModel(model, provider)
                });
            }
        }
        
        return candidates;
    }
    
    /// <summary>
    /// Check if provider supports model
    /// </summary>
    private bool ProviderSupportsModel(Provider provider, string model)
    {
        if (provider.SupportedModels == null || provider.SupportedModels.Count == 0)
            return true;
        
        var normalizedModel = model.ToLowerInvariant();
        return provider.SupportedModels.Any(m =>
        {
            var normalizedSupported = m.ToLowerInvariant();
            if (normalizedSupported.EndsWith("*"))
                return normalizedModel.StartsWith(normalizedSupported[..^1]);
            return normalizedSupported == normalizedModel;
        });
    }
    
    /// <summary>
    /// Check if account is available
    /// </summary>
    private bool IsAccountAvailable(Account account)
    {
        return account.Status == AccountStatus.Active &&
               (account.DailyLimit == null || account.TodayUsed < account.DailyLimit);
    }
    
    /// <summary>
    /// Map model name based on provider configuration
    /// </summary>
    private string MapModel(string model, Provider provider)
    {
        if (provider.ModelMappings != null && provider.ModelMappings.TryGetValue(model, out var mapped))
            return mapped;
        return model;
    }
    
    /// <summary>
    /// Round Robin selection
    /// </summary>
    private AccountSelection SelectRoundRobin(List<AccountSelection> candidates, string model)
    {
        var key = $"{model}_{candidates[0].Provider.Id}";
        
        if (!_roundRobinIndex.TryGetValue(key, out var index))
            index = 0;
        
        index = index % candidates.Count;
        var selected = candidates[index];
        
        _roundRobinIndex[key] = (index + 1) % candidates.Count;
        
        return selected;
    }
    
    /// <summary>
    /// Fill First selection - select account with least usage
    /// </summary>
    private AccountSelection SelectFillFirst(List<AccountSelection> candidates)
    {
        return candidates.OrderBy(c => c.Account.TodayUsed).First();
    }
    
    /// <summary>
    /// Failover selection - select first available account
    /// </summary>
    private AccountSelection SelectFailover(List<AccountSelection> candidates)
    {
        return candidates.First();
    }
}
