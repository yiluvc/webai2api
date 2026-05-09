using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Chat2API.Core;

/// <summary>
/// Request Log Entry
/// </summary>
public class RequestLogEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public int StatusCode { get; set; }
    public long Latency { get; set; }
    public string? RequestBody { get; set; }
    public string? ResponseBody { get; set; }
    public string? ProviderId { get; set; }
    public string? AccountId { get; set; }
    public string? Model { get; set; }
    public bool IsError => StatusCode >= 400;
}

/// <summary>
/// Request Log Manager
/// </summary>
public class RequestLogManager
{
    private readonly StorageManager _storageManager;
    private readonly List<RequestLogEntry> _logs = new();
    private readonly object _lock = new();
    private readonly int _maxEntries;
    private readonly bool _includeBodies;
    private readonly int _maxBodyChars;

    public RequestLogManager(StorageManager storageManager)
    {
        _storageManager = storageManager;
        var config = storageManager.GetConfig().RequestLogConfig;
        _maxEntries = config.MaxEntries;
        _includeBodies = config.IncludeBodies;
        _maxBodyChars = config.MaxBodyChars;
    }

    public void AddLog(RequestLogEntry entry)
    {
        lock (_lock)
        {
            _logs.Insert(0, entry);
            
            // Trim old entries
            while (_logs.Count > _maxEntries)
            {
                _logs.RemoveAt(_logs.Count - 1);
            }
        }
    }

    public List<RequestLogEntry> GetLogs(int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            return _logs.Skip(skip).Take(take).ToList();
        }
    }

    public List<RequestLogEntry> GetLogsByProvider(string providerId, int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            return _logs
                .Where(l => l.ProviderId == providerId)
                .Skip(skip)
                .Take(take)
                .ToList();
        }
    }

    public List<RequestLogEntry> GetErrorLogs(int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            return _logs
                .Where(l => l.IsError)
                .Skip(skip)
                .Take(take)
                .ToList();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _logs.Clear();
        }
    }

    public async Task<string?> ReadRequestBodyAsync(HttpRequest request)
    {
        if (!_includeBodies) return null;

        try
        {
            request.EnableBuffering();
            using var reader = new StreamReader(request.Body, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            request.Body.Position = 0;

            if (body.Length > _maxBodyChars)
            {
                body = body.Substring(0, _maxBodyChars) + "... [truncated]";
            }

            return body;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> ReadResponseBodyAsync(Stream responseBody)
    {
        if (!_includeBodies) return null;

        try
        {
            responseBody.Position = 0;
            using var reader = new StreamReader(responseBody, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            responseBody.Position = 0;

            if (body.Length > _maxBodyChars)
            {
                body = body.Substring(0, _maxBodyChars) + "... [truncated]";
            }

            return body;
        }
        catch
        {
            return null;
        }
    }
}
