using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Chat2API.Core;

/// <summary>
/// Log Level Enum
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error
}

/// <summary>
/// Application Log Entry
/// </summary>
public class AppLogEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public LogLevel Level { get; set; }
    public string Message { get; set; } = "";
    public string? AccountId { get; set; }
    public string? ProviderId { get; set; }
    public string? RequestId { get; set; }
    public Dictionary<string, object>? Data { get; set; }
}

/// <summary>
/// Application Log Manager
/// </summary>
public class AppLogManager
{
    private readonly List<AppLogEntry> _logs = new();
    private readonly object _lock = new();
    private readonly int _maxEntries;
    private readonly int _retentionDays;

    public AppLogManager(int maxEntries = 1000, int retentionDays = 7)
    {
        _maxEntries = maxEntries;
        _retentionDays = retentionDays;
    }

    public void AddLog(LogLevel level, string message, string? accountId = null, string? providerId = null, string? requestId = null, Dictionary<string, object>? data = null)
    {
        lock (_lock)
        {
            var entry = new AppLogEntry
            {
                Level = level,
                Message = message,
                AccountId = accountId,
                ProviderId = providerId,
                RequestId = requestId,
                Data = data
            };

            _logs.Insert(0, entry);

            // Trim old entries
            while (_logs.Count > _maxEntries)
            {
                _logs.RemoveAt(_logs.Count - 1);
            }

            // Remove old entries based on retention
            var cutoffTime = DateTimeOffset.UtcNow.AddDays(-_retentionDays).ToUnixTimeMilliseconds();
            _logs.RemoveAll(l => l.Timestamp < cutoffTime);
        }
    }

    public List<AppLogEntry> GetLogs(LogLevel? minLevel = null, int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            var query = _logs.AsEnumerable();

            if (minLevel.HasValue)
            {
                query = query.Where(l => l.Level >= minLevel.Value);
            }

            return query.Skip(skip).Take(take).ToList();
        }
    }

    public List<AppLogEntry> GetLogsByProvider(string providerId, int skip = 0, int take = 50)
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

    public List<AppLogEntry> GetLogsByAccount(string accountId, int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            return _logs
                .Where(l => l.AccountId == accountId)
                .Skip(skip)
                .Take(take)
                .ToList();
        }
    }

    public List<AppLogEntry> GetErrorLogs(int skip = 0, int take = 50)
    {
        lock (_lock)
        {
            return _logs
                .Where(l => l.Level == LogLevel.Error)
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

    public void Debug(string message, string? accountId = null, string? providerId = null)
    {
        AddLog(LogLevel.Debug, message, accountId, providerId);
    }

    public void Info(string message, string? accountId = null, string? providerId = null)
    {
        AddLog(LogLevel.Info, message, accountId, providerId);
    }

    public void Warn(string message, string? accountId = null, string? providerId = null)
    {
        AddLog(LogLevel.Warn, message, accountId, providerId);
    }

    public void Error(string message, string? accountId = null, string? providerId = null, Exception? ex = null)
    {
        var data = ex != null ? new Dictionary<string, object>
        {
            ["ExceptionType"] = ex.GetType().Name,
            ["StackTrace"] = ex.StackTrace ?? ""
        } : null;

        AddLog(LogLevel.Error, $"{message}: {ex?.Message}", accountId, providerId, data: data);
    }
}
