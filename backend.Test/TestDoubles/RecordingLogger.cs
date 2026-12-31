using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace backend.Test.TestDoubles;

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public ConcurrentQueue<Entry> Events { get; } = new();
    public IEnumerable<Entry> Attempts => Events.Where(e => e.Name == "ProviderAttempt");

    public record Entry(string? Name, Dictionary<string, object?> Fields, string Message, Exception? Exception);

    public void AssertExcludes(params string[] markers)
    {
        Assert.NotEmpty(Events);
        Assert.All(Events, entry =>
        {
            Assert.Null(entry.Exception);
            foreach (var marker in markers)
            {
                Assert.DoesNotContain(marker, entry.Message);
                Assert.DoesNotContain(entry.Fields.Values, value => value?.ToString()?.Contains(marker) == true);
            }
        });
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var fields = state as IEnumerable<KeyValuePair<string, object?>>;
        Events.Enqueue(new(id.Name, fields?.ToDictionary() ?? [], formatter(state, exception), exception));
    }
}
