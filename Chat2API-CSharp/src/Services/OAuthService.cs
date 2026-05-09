using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Chat2API.Services;

/// <summary>
/// OAuth Login Service - Handles authentication with various providers
/// </summary>
public interface IOAuthService
{
    Task<OAuthLoginResult> LoginWithCodeAsync(string providerId, string code, string redirectUri, CancellationToken cancellationToken = default);
    Task<string> GetAuthorizationUrlAsync(string providerId, string redirectUri, CancellationToken cancellationToken = default);
    Task<bool> RefreshTokenAsync(string accountId, CancellationToken cancellationToken = default);
    Task<bool> ValidateTokenAsync(string providerId, string token, CancellationToken cancellationToken = default);
}

public class OAuthLoginResult
{
    public bool Success { get; set; }
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public long ExpiresIn { get; set; }
    public string? TokenType { get; set; }
    public string? Scope { get; set; }
    public string? Error { get; set; }
    public string? ErrorDescription { get; set; }
}

public class OAuthService : IOAuthService
{
    private readonly HttpClient _httpClient;
    private readonly StorageManager _storageManager;
    private readonly ILogger<OAuthService>? _logger;
    private static readonly JsonSerializerOptions JsonOptions = new() 
    { 
        PropertyNameCaseInsensitive = true 
    };

    // Provider OAuth configurations
    private static readonly Dictionary<string, OAuthConfig> _providerConfigs = new()
    {
        ["openai"] = new OAuthConfig
        {
            AuthorizationUrl = "https://platform.openai.com/oauth/authorize",
            TokenUrl = "https://api.openai.com/oauth/token",
            Scopes = new[] { "model.request" }
        },
        ["anthropic"] = new OAuthConfig
        {
            AuthorizationUrl = "https://console.anthropic.com/oauth/authorize",
            TokenUrl = "https://api.anthropic.com/oauth/token",
            Scopes = new[] { "api.access" }
        },
        ["google"] = new OAuthConfig
        {
            AuthorizationUrl = "https://accounts.google.com/o/oauth2/v2/auth",
            TokenUrl = "https://oauth2.googleapis.com/token",
            Scopes = new[] { "https://www.googleapis.com/auth/generative-language" }
        },
        ["microsoft"] = new OAuthConfig
        {
            AuthorizationUrl = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize",
            TokenUrl = "https://login.microsoftonline.com/common/oauth2/v2.0/token",
            Scopes = new[] { "https://graph.microsoft.com/.default" }
        }
    };

    public OAuthService(HttpClient httpClient, StorageManager storageManager, ILogger<OAuthService>? logger = null)
    {
        _httpClient = httpClient;
        _storageManager = storageManager;
        _logger = logger;
    }

    public async Task<string> GetAuthorizationUrlAsync(string providerId, string redirectUri, CancellationToken cancellationToken = default)
    {
        if (!_providerConfigs.TryGetValue(providerId.ToLower(), out var config))
        {
            throw new InvalidOperationException($"OAuth configuration not found for provider: {providerId}");
        }

        var provider = _storageManager.GetProviderById(providerId)
            ?? throw new InvalidOperationException($"Provider not found: {providerId}");

        var clientId = provider.Credentials.GetValueOrDefault("client_id")
            ?? throw new InvalidOperationException($"Client ID not configured for provider: {providerId}");

        var state = Guid.NewGuid().ToString("N");
        
        var scopes = provider.SupportedScopes?.Any() == true 
            ? string.Join(" ", provider.SupportedScopes) 
            : string.Join(" ", config.Scopes);

        var authUrl = $"{config.AuthorizationUrl}?client_id={Uri.EscapeDataString(clientId)}" +
                     $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                     $"&response_type=code" +
                     $"&scope={Uri.EscapeDataString(scopes)}" +
                     $"&state={state}" +
                     $"&access_type=offline" +
                     $"&prompt=consent";

        // Store state for validation later (in production, use distributed cache)
        await _storageManager.SetTempValueAsync($"oauth_state:{state}", providerId, TimeSpan.FromMinutes(10));

        return authUrl;
    }

    public async Task<OAuthLoginResult> LoginWithCodeAsync(string providerId, string code, string redirectUri, CancellationToken cancellationToken = default)
    {
        if (!_providerConfigs.TryGetValue(providerId.ToLower(), out var config))
        {
            return new OAuthLoginResult 
            { 
                Success = false, 
                Error = "invalid_provider", 
                ErrorDescription = $"OAuth configuration not found for provider: {providerId}" 
            };
        }

        var provider = _storageManager.GetProviderById(providerId)
            ?? throw new InvalidOperationException($"Provider not found: {providerId}");

        var clientId = provider.Credentials.GetValueOrDefault("client_id")
            ?? throw new InvalidOperationException($"Client ID not configured for provider: {providerId}");

        var clientSecret = provider.Credentials.GetValueOrDefault("client_secret")
            ?? throw new InvalidOperationException($"Client secret not configured for provider: {providerId}");

        try
        {
            var tokenRequest = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };

            var content = new FormUrlEncodedContent(tokenRequest);
            
            var response = await _httpClient.PostAsync(config.TokenUrl, content, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogWarning("OAuth token request failed: {Status} - {Content}", response.StatusCode, responseContent);
                
                return new OAuthLoginResult
                {
                    Success = false,
                    Error = "token_request_failed",
                    ErrorDescription = responseContent
                };
            }

            var tokenResponse = JsonSerializer.Deserialize<OAuthTokenResponse>(responseContent, JsonOptions)
                ?? throw new InvalidDataException("Invalid token response from OAuth provider");

            return new OAuthLoginResult
            {
                Success = true,
                AccessToken = tokenResponse.AccessToken,
                RefreshToken = tokenResponse.RefreshToken,
                ExpiresIn = tokenResponse.ExpiresIn,
                TokenType = tokenResponse.TokenType,
                Scope = tokenResponse.Scope
            };
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "OAuth login failed for provider {ProviderId}", providerId);
            
            return new OAuthLoginResult
            {
                Success = false,
                Error = "oauth_error",
                ErrorDescription = ex.Message
            };
        }
    }

    public async Task<bool> RefreshTokenAsync(string accountId, CancellationToken cancellationToken = default)
    {
        var account = await _storageManager.GetAccountByIdAsync(accountId)
            ?? throw new InvalidOperationException($"Account not found: {accountId}");

        var provider = _storageManager.GetProviderById(account.ProviderId)
            ?? throw new InvalidOperationException($"Provider not found: {account.ProviderId}");

        if (!_providerConfigs.TryGetValue(provider.Id.ToLower(), out var config))
        {
            throw new InvalidOperationException($"OAuth configuration not found for provider: {provider.Id}");
        }

        var refreshToken = account.Credentials.GetValueOrDefault("refresh_token")
            ?? throw new InvalidOperationException($"Refresh token not available for account: {accountId}");

        var clientId = provider.Credentials.GetValueOrDefault("client_id")
            ?? throw new InvalidOperationException($"Client ID not configured for provider: {provider.Id}");

        var clientSecret = provider.Credentials.GetValueOrDefault("client_secret")
            ?? throw new InvalidOperationException($"Client secret not configured for provider: {provider.Id}");

        try
        {
            var tokenRequest = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };

            var content = new FormUrlEncodedContent(tokenRequest);
            
            var response = await _httpClient.PostAsync(config.TokenUrl, content, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogWarning("OAuth token refresh failed: {Status} - {Content}", response.StatusCode, responseContent);
                return false;
            }

            var tokenResponse = JsonSerializer.Deserialize<OAuthTokenResponse>(responseContent, JsonOptions)
                ?? throw new InvalidDataException("Invalid token response from OAuth provider");

            // Update account credentials
            var newCredentials = new Dictionary<string, string>(account.Credentials)
            {
                ["token"] = tokenResponse.AccessToken
            };

            if (!string.IsNullOrEmpty(tokenResponse.RefreshToken))
            {
                newCredentials["refresh_token"] = tokenResponse.RefreshToken;
            }

            account.Credentials = newCredentials;
            account.LastUsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await _storageManager.UpdateAccountAsync(account);

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Token refresh failed for account {AccountId}", accountId);
            return false;
        }
    }

    public async Task<bool> ValidateTokenAsync(string providerId, string token, CancellationToken cancellationToken = default)
    {
        var provider = _storageManager.GetProviderById(providerId)
            ?? throw new InvalidOperationException($"Provider not found: {providerId}");

        // Different providers have different validation endpoints
        var validationUrl = provider.Credentials.GetValueOrDefault("validation_url");
        
        if (string.IsNullOrEmpty(validationUrl))
        {
            // Default: try to call a simple API endpoint
            validationUrl = $"{provider.ApiEndpoint}/models";
        }

        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, validationUrl);
            request.Headers.Add("Authorization", $"Bearer {token}");

            var response = await _httpClient.SendAsync(request, cancellationToken);
            
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Token validation failed for provider {ProviderId}", providerId);
            return false;
        }
    }

    private class OAuthConfig
    {
        public string AuthorizationUrl { get; set; } = "";
        public string TokenUrl { get; set; } = "";
        public string[] Scopes { get; set; } = Array.Empty<string>();
    }

    private class OAuthTokenResponse
    {
        public string AccessToken { get; set; } = "";
        public string? RefreshToken { get; set; }
        public long ExpiresIn { get; set; }
        public string TokenType { get; set; } = "Bearer";
        public string? Scope { get; set; }
    }
}
