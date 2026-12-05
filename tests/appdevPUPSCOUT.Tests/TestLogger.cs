using Microsoft.Extensions.Logging;

namespace appdevPUPSCOUT.Tests;

public sealed class TestLogger<T> : ILogger<T>
{
    private readonly object _lock = new();
    private readonly List<(LogLevel Level, string Message)> _entries = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (_lock)
        {
            _entries.Add((logLevel, formatter(state, exception)));
        }
    }

    public IReadOnlyList<(LogLevel Level, string Message)> Entries
    {
        get
        {
            lock (_lock)
            {
                return _entries.ToList();
            }
        }
    }

    public IReadOnlyList<string> Messages => Entries.Select(entry => entry.Message).ToList();
}
