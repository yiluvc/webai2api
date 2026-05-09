using System;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;

namespace Chat2API.Middleware;

/// <summary>
/// JWT Authentication Middleware for Management API
/// </summary>
public class JwtAuthOptions
{
    public string SecretKey { get; set; } = "Chat2API-Secret-Key-Change-In-Production-2024!";
    public string Issuer { get; set; } = "Chat2API";
    public string Audience { get; set; } = "Chat2API-Users";
    public int TokenExpirationMinutes { get; set; } = 60;
}

public interface IJwtAuthService
{
    string GenerateToken(string username, string[] roles);
    ClaimsPrincipal? ValidateToken(string token);
    Task<bool> AuthenticateAsync(HttpContext context);
}

public class JwtAuthService : IJwtAuthService
{
    private readonly JwtAuthOptions _options;
    private readonly StorageManager _storageManager;
    private static readonly ConcurrentDictionary<string, DateTime> _blacklistedTokens = new();

    public JwtAuthService(JwtAuthOptions options, StorageManager storageManager)
    {
        _options = options;
        _storageManager = storageManager;
    }

    public string GenerateToken(string username, string[] roles)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SecretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, username),
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_options.TokenExpirationMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        if (_blacklistedTokens.ContainsKey(token))
        {
            return null;
        }

        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(_options.SecretKey);

        try
        {
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = _options.Issuer,
                ValidateAudience = true,
                ValidAudience = _options.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };

            var principal = tokenHandler.ValidateToken(token, validationParameters, out _);
            return principal;
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> AuthenticateAsync(HttpContext context)
    {
        var authHeader = context.Request.Headers["Authorization"];
        
        if (StringValues.IsNullOrEmpty(authHeader))
        {
            return false;
        }

        var header = authHeader.ToString();
        
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = header.Substring("Bearer ".Length).Trim();
        var principal = ValidateToken(token);

        if (principal == null)
        {
            return false;
        }

        // Check if user exists and is enabled
        var username = principal.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(username))
        {
            return false;
        }

        var config = await _storageManager.GetConfigAsync();
        
        // If admin mode is enabled, check against stored admin users
        if (config.RequireAdminAuth)
        {
            var isAdmin = config.AdminUsers?.Contains(username, StringComparer.OrdinalIgnoreCase) == true;
            if (!isAdmin)
            {
                return false;
            }
        }

        context.User = principal;
        return true;
    }

    public void BlacklistToken(string token, TimeSpan duration)
    {
        _blacklistedTokens[token] = DateTime.UtcNow.Add(duration);
        
        // Cleanup old entries
        var now = DateTime.UtcNow;
        foreach (var kvp in _blacklistedTokens.ToList())
        {
            if (kvp.Value < now)
            {
                _blacklistedTokens.TryRemove(kvp.Key, out _);
            }
        }
    }
}

/// <summary>
/// Extension methods for JWT authentication
/// </summary>
public static class JwtAuthExtensions
{
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtOptions = new JwtAuthOptions();
        configuration.GetSection("JwtAuth").Bind(jwtOptions);

        services.AddSingleton(jwtOptions);
        services.AddSingleton<IJwtAuthService, JwtAuthService>();

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
        });

        services.AddAuthorization();

        return services;
    }

    public static IApplicationBuilder UseJwtAuthentication(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }
}
