using System;
using System.Threading;
using System.Threading.Tasks;
using Chat2API.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chat2API.Server;

public class Program
{
    public static async Task Main(string[] args)
    {
        Console.WriteLine("Chat2API Server starting...");
        
        // Initialize storage manager
        var storageManager = new StorageManager();
        await storageManager.InitializeAsync();
        
        // Add built-in providers if none exist
        var providers = storageManager.GetProviders();
        if (providers.Count == 0)
        {
            Console.WriteLine("No providers found, adding built-in providers...");
            foreach (var builtinProvider in BuiltinProviders.GetAll())
            {
                await storageManager.AddProviderAsync(builtinProvider);
            }
        }
        
        // Create proxy service
        var proxyService = new ProxyService(storageManager);
        
        // Build and run web host
        var host = WebApplication.CreateBuilder(args);
        host.Services.AddSingleton(storageManager);
        host.Services.AddSingleton(proxyService);
        
        var app = host.Build();
        
        // Configure middleware
        app.UseCors(builder => builder
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader());
        
        app.Use(async (context, next) =>
        {
            var startTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await next();
            var latency = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime;
            
            if (context.Response.StatusCode >= 400 || latency > 1500)
            {
                storageManager.AddLog("warn", 
                    $"{context.Request.Method} {context.Request.Path} {context.Response.StatusCode} {latency}ms");
            }
        });
        
        // Setup routes
        SetupRoutes(app, storageManager, proxyService);
        
        var config = storageManager.GetConfig();
        var url = $"http://{config.ProxyHost}:{config.ProxyPort}";
        
        Console.WriteLine($"Chat2API Server listening on {url}");
        Console.WriteLine("Press Ctrl+C to stop");
        
        await app.RunAsync();
    }
    
    private static void SetupRoutes(WebApplication app, StorageManager storageManager, ProxyService proxyService)
    {
        // Health check
        app.MapGet("/", () => Results.Json(new 
        { 
            name = "Chat2API", 
            version = "1.0.0",
            description = "OpenAI-compatible API proxy for multiple AI providers"
        }));
        
        app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTimeOffset.UtcNow }));
        
        // Models endpoint
        app.MapGet("/v1/models", () => Results.Json(proxyService.GetAvailableModels()));
        
        // Chat completions endpoint
        app.MapPost("/v1/chat/completions", async (HttpRequest request, CancellationToken ct) =>
        {
            try
            {
                var chatRequest = await System.Text.Json.JsonSerializer.DeserializeAsync<ChatCompletionRequest>(
                    request.Body, cancellationToken: ct);
                
                if (chatRequest == null)
                {
                    return Results.BadRequest(new { error = "Invalid request body" });
                }
                
                if (string.IsNullOrEmpty(chatRequest.Model))
                {
                    return Results.BadRequest(new { error = "Missing required field: model" });
                }
                
                if (chatRequest.Messages == null || chatRequest.Messages.Count == 0)
                {
                    return Results.BadRequest(new { error = "Missing required field: messages" });
                }
                
                var response = await proxyService.ProcessChatCompletionAsync(chatRequest, ct);
                return Results.Json(response);
            }
            catch (InvalidOperationException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                storageManager.AddLog("error", $"Chat completion error: {ex.Message}");
                return Results.StatusCode(500);
            }
        });
        
        // Stats endpoint
        app.MapGet("/stats", () =>
        {
            var config = storageManager.GetConfig();
            var providers = storageManager.GetProviders();
            var accounts = storageManager.GetAccounts();
            
            return Results.Json(new
            {
                totalProviders = providers.Count,
                enabledProviders = providers.Count(p => p.Enabled),
                totalAccounts = accounts.Count,
                activeAccounts = accounts.Count(a => a.Status == AccountStatus.Active),
                proxyPort = config.ProxyPort,
                loadBalanceStrategy = config.LoadBalanceStrategy.ToString()
            });
        });
    }
}
