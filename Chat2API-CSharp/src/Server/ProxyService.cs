using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Chat2API.Core;

namespace Chat2API.Server;

/// <summary>
/// Proxy Service - Handles request forwarding to AI providers
/// </summary>
public class ProxyService
{
    private readonly StorageManager _storageManager;
    private readonly LoadBalancer _loadBalancer;
    private readonly HttpClient _httpClient;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProxyService(StorageManager storageManager)
    {
        _storageManager = storageManager;
        _loadBalancer = new LoadBalancer(storageManager);
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(2)
        };
    }

    /// <summary>
    /// Process chat completion request
    /// </summary>
    public async Task<ChatCompletionResponse> ProcessChatCompletionAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        var config = _storageManager.GetConfig();
        
        // Select account using load balancer
        var selection = _loadBalancer.SelectAccount(
            request.Model,
            config.LoadBalanceStrategy);
        
        if (selection == null)
        {
            throw new InvalidOperationException($"No available account for model: {request.Model}");
        }

        var provider = selection.Provider;
        var account = selection.Account;
        var actualModel = selection.ActualModel;

        // Build request URL
        var baseUrl = provider.ApiEndpoint;
        var chatPath = provider.ChatPath ?? "/chat/completions";
        var url = $"{baseUrl}{chatPath}";

        // Prepare headers
        var headers = new Dictionary<string, string>(provider.Headers);
        
        // Add authentication based on auth type
        switch (provider.AuthType)
        {
            case AuthType.Token:
            case AuthType.UserToken:
                var token = account.Credentials.GetValueOrDefault("token", "");
                headers["Authorization"] = $"Bearer {token}";
                break;
            case AuthType.Cookie:
                var cookie = account.Credentials.GetValueOrDefault("cookie", "");
                headers["Cookie"] = cookie;
                break;
            case AuthType.JWT:
                var jwt = account.Credentials.GetValueOrDefault("jwt", "");
                headers["Authorization"] = $"Bearer {jwt}";
                break;
            case AuthType.RefreshToken:
                var refreshToken = account.Credentials.GetValueOrDefault("refresh_token", "");
                headers["Authorization"] = $"Bearer {refreshToken}";
                break;
        }

        // Prepare request body
        var requestBody = new
        {
            model = actualModel,
            messages = request.Messages,
            temperature = request.Temperature,
            top_p = request.TopP,
            stream = false,
            max_tokens = request.MaxTokens,
            web_search = request.WebSearch,
            reasoning_effort = request.ReasoningEffort ?? request.ReasoningEffortCamel,
            deep_research = request.DeepResearch
        };

        var content = new StringContent(
            JsonSerializer.Serialize(requestBody, JsonOptions),
            Encoding.UTF8,
            "application/json");

        // Send request
        var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = content
        };

        foreach (var header in headers)
        {
            httpRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _loadBalancer.MarkAccountFailed(account.Id);
            throw new HttpRequestException($"Provider request failed: {response.StatusCode} - {responseContent}");
        }

        // Parse response
        var result = JsonSerializer.Deserialize<ChatCompletionResponse>(responseContent, JsonOptions)
            ?? throw new InvalidDataException("Invalid response from provider");

        // Update statistics
        account.RequestCount++;
        account.TodayUsed++;
        account.LastUsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await _storageManager.UpdateAccountAsync(account);

        _loadBalancer.ClearAccountFailure(account.Id);

        return result;
    }

    /// <summary>
    /// Get available models
    /// </summary>
    public ModelsResponse GetAvailableModels()
    {
        var providers = _storageManager.GetProviders().Where(p => p.Enabled).ToList();
        var models = new List<ModelInfo>();
        var created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        foreach (var provider in providers)
        {
            var accounts = _storageManager.GetAccountsByProviderId(provider.Id, true);
            if (accounts.Count == 0)
                continue;

            var providerModels = provider.SupportedModels ?? new List<string> { "*" };
            
            foreach (var model in providerModels)
            {
                models.Add(new ModelInfo
                {
                    Id = model,
                    Object = "model",
                    Created = created,
                    OwnedBy = provider.Name
                });
            }
        }

        return new ModelsResponse
        {
            Object = "list",
            Data = models
        };
    }
}
