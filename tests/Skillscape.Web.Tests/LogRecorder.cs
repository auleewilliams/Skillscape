using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Skillscape.Web.Tests;

/// <summary>Keeps the application's own log entries so tests can check what an operator would see.</summary>
internal sealed class LogRecorder : ILoggerProvider
{
    private readonly List<LogEntry> _entries = [];

    internal LogEntry[] Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    /// <summary>Replace bUnit's silent logger for components created after this call.</summary>
    internal static LogRecorder Register(IServiceCollection services)
    {
        var recorder = new LogRecorder();
        services.AddSingleton(LoggerFactory.Create(logging => logging.AddProvider(recorder)));
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        return recorder;
    }

    ILogger ILoggerProvider.CreateLogger(string categoryName) => new Recorder(this, categoryName);

    void IDisposable.Dispose() { }

    private sealed class Recorder(LogRecorder owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => category.StartsWith("Skillscape.", StringComparison.Ordinal);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                lock (owner._entries)
                {
                    owner._entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
                }
            }
        }
    }
}

/// <summary>One formatted entry, with its exception kept separate from the message.</summary>
internal sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);
