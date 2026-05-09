using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Chat2API.Core;

/// <summary>
/// Session Record - Tracks conversation sessions per account
/// </summary>
public class SessionRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string AccountId { get; set; } = "";
    public string ProviderId { get; set; } = "";
    public string Model { get; set; } = "";
    public List<ChatMessage> Messages { get; set; } = new();
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long LastActivityAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public bool IsExpired => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - LastActivityAt > SessionTimeout * 60 * 1000;

    public int SessionTimeout { get; set; } = 30; // minutes
}

/// <summary>
/// Chat Message
/// </summary>
public class ChatMessage
{
    public string Role { get; set; } = "";
    public string? Content { get; set; }
    public List<ToolCall>? ToolCalls { get; set; }
    public string? ToolCallId { get; set; }
    public string? Name { get; set; }
}

/// <summary>
/// Tool Call
/// </summary>
public class ToolCall
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "function";
    public FunctionCall? Function { get; set; }
}

/// <summary>
/// Function Call
/// </summary>
public class FunctionCall
{
    public string Name { get; set; } = "";
    public string Arguments { get; set; } = "";
}

/// <summary>
/// Session Manager - Manages conversation sessions for context preservation
/// </summary>
public class SessionManager
{
    private readonly StorageManager _storageManager;
    private readonly Dictionary<string, SessionRecord> _sessions = new();
    private readonly object _lock = new();
    private readonly int _maxSessionsPerAccount;
    private readonly int _maxMessagesPerSession;
    private readonly bool _deleteAfterTimeout;

    public SessionManager(StorageManager storageManager)
    {
        _storageManager = storageManager;
        var config = storageManager.GetConfig().SessionConfig;
        _maxSessionsPerAccount = config.MaxSessionsPerAccount;
        _maxMessagesPerSession = config.MaxMessagesPerSession;
        _deleteAfterTimeout = config.DeleteAfterTimeout;
    }

    public SessionRecord GetOrCreateSession(string accountId, string providerId, string model)
    {
        lock (_lock)
        {
            var sessionKey = $"{accountId}_{model}";

            if (_sessions.TryGetValue(sessionKey, out var existing))
            {
                if (!existing.IsExpired)
                {
                    existing.LastActivityAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    return existing;
                }

                // Session expired, remove it
                if (_deleteAfterTimeout)
                {
                    _sessions.Remove(sessionKey);
                }
            }

            // Create new session
            var newSession = new SessionRecord
            {
                AccountId = accountId,
                ProviderId = providerId,
                Model = model,
                SessionTimeout = _storageManager.GetConfig().SessionConfig.SessionTimeout
            };

            // Enforce max sessions per account
            var accountSessions = _sessions.Values.Where(s => s.AccountId == accountId).ToList();
            while (accountSessions.Count >= _maxSessionsPerAccount)
            {
                var oldest = accountSessions.OrderBy(s => s.CreatedAt).First();
                _sessions.Remove(oldest.Id);
                accountSessions.RemoveAt(0);
            }

            _sessions[sessionKey] = newSession;
            return newSession;
        }
    }

    public void AddMessage(string sessionId, ChatMessage message)
    {
        lock (_lock)
        {
            var session = _sessions.Values.FirstOrDefault(s => s.Id == sessionId);
            if (session == null) return;

            session.Messages.Add(message);
            session.LastActivityAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            // Trim messages if exceeds limit
            while (session.Messages.Count > _maxMessagesPerSession)
            {
                session.Messages.RemoveAt(0);
            }
        }
    }

    public List<ChatMessage> GetSessionMessages(string sessionId)
    {
        lock (_lock)
        {
            var session = _sessions.Values.FirstOrDefault(s => s.Id == sessionId);
            return session?.Messages.ToList() ?? new List<ChatMessage>();
        }
    }

    public void ClearSession(string sessionId)
    {
        lock (_lock)
        {
            var session = _sessions.Values.FirstOrDefault(s => s.Id == sessionId);
            if (session != null)
            {
                _sessions.Remove(session.Id);
            }
        }
    }

    public void ClearAccountSessions(string accountId)
    {
        lock (_lock)
        {
            var toRemove = _sessions.Values.Where(s => s.AccountId == accountId).Select(s => s.Id).ToList();
            foreach (var id in toRemove)
            {
                _sessions.Remove(id);
            }
        }
    }

    public int GetActiveSessionCount()
    {
        lock (_lock)
        {
            return _sessions.Count(s => !s.Value.IsExpired);
        }
    }

    public void CleanupExpiredSessions()
    {
        lock (_lock)
        {
            var expired = _sessions.Values.Where(s => s.IsExpired).Select(s => s.Id).ToList();
            foreach (var id in expired)
            {
                _sessions.Remove(id);
            }
        }
    }
}
