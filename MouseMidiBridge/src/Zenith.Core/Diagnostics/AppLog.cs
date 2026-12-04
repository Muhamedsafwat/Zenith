namespace Zenith.Core.Diagnostics;

public enum LogLevel
{
    Info,
    Warning,
    Error
}

public sealed record LogEntry(DateTimeOffset Timestamp, LogLevel Level, string Message)
{
    public string TimeText => Timestamp.ToString("HH:mm:ss.fff");
    public string LevelText => Level.ToString().ToUpperInvariant();
}

/// <summary>Bounded in-memory application log. The UI drains it on its own timer.</summary>
public sealed class AppLog
{
    private readonly object _sync = new();
    private readonly Queue<LogEntry> _entries = new();
    private const int MaximumEntries = 2000;

    public event Action<LogEntry>? EntryAdded;

    public void Info(string message) => Write(LogLevel.Info, message);
    public void Warning(string message) => Write(LogLevel.Warning, message);
    public void Error(string message) => Write(LogLevel.Error, message);

    public void Write(LogLevel level, string message)
    {
        var entry = new LogEntry(DateTimeOffset.Now, level, message ?? "");
        lock (_sync)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > MaximumEntries)
            {
                _entries.Dequeue();
            }
        }

        EntryAdded?.Invoke(entry);
    }

    public IReadOnlyList<LogEntry> Snapshot()
    {
        lock (_sync)
        {
            return _entries.ToArray();
        }
    }

    public IReadOnlyList<LogEntry> Drain(int maximum = 200)
    {
        lock (_sync)
        {
            var count = Math.Min(maximum, _entries.Count);
            var result = new LogEntry[count];
            for (var i = 0; i < count; i++)
            {
                result[i] = _entries.Dequeue();
            }

            return result;
        }
    }
}
