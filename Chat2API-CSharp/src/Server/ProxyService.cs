using System;
using System.Collections.Concurrent;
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
/// Proxy Service - Handles request forwarding to AI providers with stream support
/// </summary>
public class ProxyService
{
    private readonly StorageManager _storageManager;
    private readonly LoadBalancer _loadBalancer;
    private readonly HttpClient _httpClient;
    private readonly StreamHandler _streamHandler;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> _sessionSemaphores = new();

    public ProxyService(StorageManager storageManager, StreamHandler streamHandler)
    {
        _storageManager = storageManager;
        _loadBalancer = new LoadBalancer(storageManager);
        _streamHandler = streamHandler;
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
    }

    /// <summary>
    /// Process chat completion request (non-streaming)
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
    /// Process streaming chat completion request
    /// </summary>
    public async Task ProcessStreamChatCompletionAsync(
        ChatCompletionRequest request,
        Stream outputStream,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        var semaphore = _sessionSemaphores.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
        
        await semaphore.WaitAsync(cancellationToken);
        try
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

            // Prepare request body with stream=true
            var requestBody = new
            {
                model = actualModel,
                messages = request.Messages,
                temperature = request.Temperature,
                top_p = request.TopP,
                stream = true,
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

            var response = await _httpClient.SendAsync(
                httpRequest, 
                HttpCompletionOption.ResponseHeadersRead, 
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
                _loadBalancer.MarkAccountFailed(account.Id);
                throw new HttpRequestException($"Provider request failed: {response.StatusCode} - {errorContent}");
            }

            // Process SSE stream
            await ProcessSSEStreamAsync(response, outputStream, account.Id, sessionId, cancellationToken);

            // Update statistics after successful stream
            account.RequestCount++;
            account.TodayUsed++;
            account.LastUsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await _storageManager.UpdateAccountAsync(account);

            _loadBalancer.ClearAccountFailure(account.Id);
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Process Server-Sent Events stream
    /// </summary>
    private async Task ProcessSSEStreamAsync(
        HttpResponseMessage response,
        Stream outputStream,
        string accountId,
        string sessionId,
        CancellationToken cancellationToken)
    {
        using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(responseStream, Encoding.UTF8);
        using var writer = new StreamWriter(outputStream, Encoding.UTF8) { AutoFlush = true };

        var sb = new StringBuilder();
        
        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            
            if (string.IsNullOrEmpty(line))
            {
                // Empty line indicates end of SSE event
                if (sb.Length > 0)
                {
                    var eventData = sb.ToString();
                    
                    // Process through stream handler for logging/transformation
                    await _streamHandler.ProcessChunkAsync(sessionId, eventData, cancellationToken);
                    
                    // Write to output
                    await writer.WriteLineAsync(eventData);
                    await writer.WriteLineAsync();
                    
                    sb.Clear();
                }
                continue;
            }

            if (line.StartsWith("data: "))
            {
                var data = line.Substring(6);
                
                // Check for [DONE] marker
                if (data.Trim() == "[DONE]")
                {
                    await writer.WriteLineAsync("data: [DONE]");
                    await writer.WriteLineAsync();
                    break;
                }

                sb.AppendLine(line);
            }
            else if (line.StartsWith(":"))
            {
                // Comment line, pass through
                await writer.WriteLineAsync(line);
            }
            else
            {
                sb.AppendLine(line);
            }
        }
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
