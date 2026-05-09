using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Chat2API.Core;

/// <summary>
/// Storage Manager - Handles persistence of accounts, providers, and configuration
/// </summary>
public class StorageManager
{
    private readonly string _dataPath;
    private readonly string _accountsFile;
    private readonly string _providersFile;
    private readonly string _configFile;
    
    private List<Account> _accounts = new();
    private List<Provider> _providers = new();
    private AppConfig _config = new();
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
    
    public StorageManager(string? dataPath = null)
    {
        _dataPath = dataPath ?? GetDefaultDataPath();
        _accountsFile = Path.Combine(_dataPath, "accounts.json");
        _providersFile = Path.Combine(_dataPath, "providers.json");
        _configFile = Path.Combine(_dataPath, "config.json");
        
        Directory.CreateDirectory(_dataPath);
    }
    
    private static string GetDefaultDataPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Chat2API");
    }
    
    /// <summary>
    /// Initialize storage - load all data from files
    /// </summary>
    public async Task InitializeAsync()
    {
        await LoadAccountsAsync();
        await LoadProvidersAsync();
        await LoadConfigAsync();
    }
    
    #region Accounts
    
    public List<Account> GetAccounts() => new(_accounts);
    
    public List<Account> GetAccountsByProviderId(string providerId, bool onlyActive = false)
    {
        var query = _accounts.FindAll(a => a.ProviderId == providerId);
        if (onlyActive)
        {
            query = query.FindAll(a => a.Status == AccountStatus.Active);
        }
        return query;
    }
    
    public Account? GetAccountById(string id) => _accounts.Find(a => a.Id == id);
    
    public async Task AddAccountAsync(Account account)
    {
        account.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        account.UpdatedAt = account.CreatedAt;
        _accounts.Add(account);
        await SaveAccountsAsync();
    }
    
    public async Task UpdateAccountAsync(Account account)
    {
        account.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var index = _accounts.FindIndex(a => a.Id == account.Id);
        if (index >= 0)
        {
            _accounts[index] = account;
            await SaveAccountsAsync();
        }
    }
    
    public async Task DeleteAccountAsync(string id)
    {
        _accounts.RemoveAll(a => a.Id == id);
        await SaveAccountsAsync();
    }
    
    private async Task LoadAccountsAsync()
    {
        if (File.Exists(_accountsFile))
        {
            var json = await File.ReadAllTextAsync(_accountsFile);
            _accounts = JsonSerializer.Deserialize<List<Account>>(json, JsonOptions) ?? new List<Account>();
        }
    }
    
    private async Task SaveAccountsAsync()
    {
        var json = JsonSerializer.Serialize(_accounts, JsonOptions);
        await File.WriteAllTextAsync(_accountsFile, json);
    }
    
    #endregion
    
    #region Providers
    
    public List<Provider> GetProviders() => new(_providers);
    
    public Provider? GetProviderById(string id) => _providers.Find(p => p.Id == id);
    
    public async Task AddProviderAsync(Provider provider)
    {
        provider.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        provider.UpdatedAt = provider.CreatedAt;
        _providers.Add(provider);
        await SaveProvidersAsync();
    }
    
    public async Task UpdateProviderAsync(Provider provider)
    {
        provider.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var index = _providers.FindIndex(p => p.Id == provider.Id);
        if (index >= 0)
        {
            _providers[index] = provider;
            await SaveProvidersAsync();
        }
    }
    
    public async Task DeleteProviderAsync(string id)
    {
        // Also delete associated accounts
        _accounts.RemoveAll(a => a.ProviderId == id);
        await SaveAccountsAsync();
        
        _providers.RemoveAll(p => p.Id == id);
        await SaveProvidersAsync();
    }
    
    private async Task LoadProvidersAsync()
    {
        if (File.Exists(_providersFile))
        {
            var json = await File.ReadAllTextAsync(_providersFile);
            _providers = JsonSerializer.Deserialize<List<Provider>>(json, JsonOptions) ?? new List<Provider>();
        }
    }
    
    private async Task SaveProvidersAsync()
    {
        var json = JsonSerializer.Serialize(_providers, JsonOptions);
        await File.WriteAllTextAsync(_providersFile, json);
    }
    
    #endregion
    
    #region Configuration
    
    public AppConfig GetConfig() => _config;
    
    public async Task UpdateConfigAsync(AppConfig config)
    {
        _config = config;
        await SaveConfigAsync();
    }
    
    public void UpdateConfig(Action<AppConfig> updateAction)
    {
        updateAction(_config);
        _ = SaveConfigAsync(); // Fire and forget for sync API
    }
    
    private async Task LoadConfigAsync()
    {
        if (File.Exists(_configFile))
        {
            var json = await File.ReadAllTextAsync(_configFile);
            _config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        }
        else
        {
            await SaveConfigAsync(); // Save default config
        }
    }
    
    private async Task SaveConfigAsync()
    {
        var json = JsonSerializer.Serialize(_config, JsonOptions);
        await File.WriteAllTextAsync(_configFile, json);
    }
    
    #endregion
    
    #region Logging
    
    public void AddLog(string level, string message, object? data = null)
    {
        // TODO: Implement proper logging to file
        Console.WriteLine($"[{level.ToUpper()}] {message}");
        if (data != null)
        {
            Console.WriteLine(JsonSerializer.Serialize(data, JsonOptions));
        }
    }
    
    #endregion
}
