namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

/// <summary>
/// Records every log entry with its formatted message and structured properties.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider, ILogger {

	public ConcurrentQueue<(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Properties)> Entries { get; } = [];

	public ILogger CreateLogger(string categoryName) => this;

	public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(
		LogLevel logLevel,
		EventId eventId,
		TState state,
		Exception? exception,
		Func<TState, Exception?, string> formatter) {

		Dictionary<string, object?> properties = [];
		if (state is IEnumerable<KeyValuePair<string, object?>> pairs) {
			foreach (var pair in pairs) {
				properties[pair.Key] = pair.Value;
			}
		}
		this.Entries.Enqueue((logLevel, formatter(state, exception), properties));
	}

	public void Dispose() {
	}

}
