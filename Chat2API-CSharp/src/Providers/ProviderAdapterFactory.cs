using System;
using System.Collections.Generic;
using Chat2API.Core;

namespace Chat2API.Providers;

/// <summary>
/// Provider Adapter Factory - Creates appropriate adapter based on provider type
/// </summary>
public static class ProviderAdapterFactory
{
    private static readonly Dictionary<string, Func<Provider, Account, IProviderAdapter>> AdapterFactories = new()
    {
        ["deepseek"] = (p, a) => new DeepSeekAdapter(p, a),
        ["glm"] = (p, a) => new GlmAdapter(p, a),
        ["kimi"] = (p, a) => new KimiAdapter(p, a),
        ["minimax"] = (p, a) => new MiniMaxAdapter(p, a),
        ["mimo"] = (p, a) => new MimoAdapter(p, a),
        ["perplexity"] = (p, a) => new PerplexityAdapter(p, a),
        ["qwen"] = (p, a) => new QwenAdapter(p, a),
        ["qwen-ai"] = (p, a) => new QwenAiAdapter(p, a),
        ["zai"] = (p, a) => new ZaiAdapter(p, a),
    };

    /// <summary>
    /// Creates an adapter for the specified provider
    /// </summary>
    public static IProviderAdapter CreateAdapter(Provider provider, Account account)
    {
        var providerId = provider.Id?.ToLowerInvariant();
        
        // Try to find a specific adapter
        if (!string.IsNullOrEmpty(providerId) && AdapterFactories.TryGetValue(providerId, out var factory))
        {
            return factory(provider, account);
        }

        // Fallback: try to detect by API endpoint
        if (!string.IsNullOrEmpty(provider.ApiEndpoint))
        {
            var endpoint = provider.ApiEndpoint.ToLowerInvariant();
            
            if (endpoint.Contains("deepseek"))
                return new DeepSeekAdapter(provider, account);
            if (endpoint.Contains("chatglm") || endpoint.Contains("glm"))
                return new GlmAdapter(provider, account);
            if (endpoint.Contains("kimi"))
                return new KimiAdapter(provider, account);
            if (endpoint.Contains("minimax"))
                return new MiniMaxAdapter(provider, account);
            if (endpoint.Contains("xiaomimimo"))
                return new MimoAdapter(provider, account);
            if (endpoint.Contains("perplexity"))
                return new PerplexityAdapter(provider, account);
            if (endpoint.Contains("qianwen"))
                return new QwenAdapter(provider, account);
            if (endpoint.Contains("chat.qwen"))
                return new QwenAiAdapter(provider, account);
            if (endpoint.Contains("z.ai"))
                return new ZaiAdapter(provider, account);
        }

        // Default: throw exception for unsupported provider
        throw new NotSupportedException($"No adapter found for provider: {provider.Id ?? "unknown"}");
    }

    /// <summary>
    /// Gets all supported provider IDs
    /// </summary>
    public static IEnumerable<string> GetSupportedProviders()
    {
        return AdapterFactories.Keys;
    }

    /// <summary>
    /// Checks if a provider is supported
    /// </summary>
    public static bool IsSupported(string providerId)
    {
        return !string.IsNullOrEmpty(providerId) && 
               AdapterFactories.ContainsKey(providerId.ToLowerInvariant());
    }

    /// <summary>
    /// Registers a custom adapter factory
    /// </summary>
    public static void RegisterAdapter(string providerId, Func<Provider, Account, IProviderAdapter> factory)
    {
        AdapterFactories[providerId.ToLowerInvariant()] = factory;
    }
}
