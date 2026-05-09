using System;
using System.Threading;
using System.Threading.Tasks;
using Chat2API.Core;
using Chat2API.Middleware;
using Chat2API.Services;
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
        
        // Initialize stream handler
        var streamHandler = new StreamHandler(storageManager);
        
        // Create proxy service with stream handler
        var proxyService = new ProxyService(storageManager, streamHandler);
        
        // Build and run web host
        var host = WebApplication.CreateBuilder(args);
        host.Services.AddSingleton(storageManager);
        host.Services.AddSingleton(proxyService);
        host.Services.AddSingleton(streamHandler);
        host.Services.AddSingleton<IHttpClientFactory>(new DefaultHttpClientFactory());
        host.Services.AddScoped<ProviderStatusChecker>();
        host.Services.AddScoped<OAuthService>();
        
        // Add JWT authentication
        var config = storageManager.GetConfig();
        host.Configuration["JwtAuth:SecretKey"] = "Chat2API-Secret-Key-Change-In-Production-2024!";
        host.Services.AddJwtAuthentication(host.Configuration);
        
        // Add Blazor Server
        host.Services.AddRazorComponents().AddInteractiveServerComponents();
        
        var app = host.Build();
        
        // Configure middleware
        app.UseCors(builder => builder
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader());
        
        app.UseJwtAuthentication();
        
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
        
        // Setup Blazor routes
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        
        // Setup API routes
        SetupRoutes(app, storageManager, proxyService, streamHandler);
        SetupManagementApi(app, storageManager);
        
        url = $"http://{config.ProxyHost}:{config.ProxyPort}";
        var webUrl = $"http://{config.ProxyHost}:{config.ProxyPort}/web";
        
        Console.WriteLine($"Chat2API Server listening on {url}");
        Console.WriteLine($"Web Management Interface: {webUrl}");
        Console.WriteLine("Press Ctrl+C to stop");
        
        // Start periodic status checks
        var statusChecker = app.Services.GetRequiredService<ProviderStatusChecker>();
        using var cts = new CancellationTokenSource();
        _ = statusChecker.StartPeriodicChecksAsync(cts.Token);
        
        await app.RunAsync();
    }
    
    private static void SetupRoutes(WebApplication app, StorageManager storageManager, ProxyService proxyService, StreamHandler streamHandler)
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
        
        // Chat completions endpoint (non-streaming)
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
        
        // Chat completions endpoint (streaming)
        app.MapPost("/v1/chat/completions", async (HttpRequest request, CancellationToken ct) =>
        {
            try
            {
                var chatRequest = await System.Text.Json.JsonSerializer.DeserializeAsync<ChatCompletionRequest>(
                    request.Body, cancellationToken: ct);
                
                if (chatRequest == null || !chatRequest.Stream)
                {
                    return Results.BadRequest(new { error = "Invalid stream request" });
                }
                
                var sessionId = Guid.NewGuid().ToString("N")[..8];
                request.HttpContext.Response.Headers.ContentType = "text/event-stream";
                
                await proxyService.ProcessStreamChatCompletionAsync(chatRequest, request.HttpContext.Response.Body, sessionId, ct);
            }
            catch (InvalidOperationException ex)
            {
                storageManager.AddLog("error", $"Stream error: {ex.Message}");
            }
            catch (Exception ex)
            {
                storageManager.AddLog("error", $"Stream error: {ex.Message}");
            }
        }).WithOpenApi();
        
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
    
    private static void SetupManagementApi(WebApplication app, StorageManager storageManager)
    {
        // Management API routes would be added here via the ManagementController
        // This is handled by ASP.NET Core MVC
    }
}

public class DefaultHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
    {
        return new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
    }
}
