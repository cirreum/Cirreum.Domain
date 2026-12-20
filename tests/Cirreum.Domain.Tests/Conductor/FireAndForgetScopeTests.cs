namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Fire-and-forget handlers may still run after the request that published the event has ended.</summary>
public class FireAndForgetScopeTests {

	public sealed record LateEvent : IDomainEvent;

	public sealed class Connection : IDisposable {
		public TaskCompletionSource Disposed { get; } = new();
		public bool IsOpen => !this.Disposed.Task.IsCompleted;
		public void Dispose() => this.Disposed.TrySetResult();
	}

	public sealed class Signals {
		public TaskCompletionSource RequestEnded { get; } = new();
		public TaskCompletionSource<(Connection Connection, bool WasOpen)> Handled { get; } = new();
	}

	public sealed class LateHandler(Connection connection, Signals signals) : IDomainEventHandler<LateEvent> {
		public async Task HandleAsync(LateEvent domainEvent, CancellationToken cancellationToken = default) {
			await signals.RequestEnded.Task;
			signals.Handled.SetResult((connection, connection.IsOpen));
		}
	}

	[Fact]
	public async Task Handler_keeps_its_scoped_services_until_it_finishes() {
		var signals = new Signals();
		var services = new ServiceCollection();
		services.AddLogging();
		services.AddSingleton(signals);
		services.AddScoped<Connection>();
		services.AddConductor(builder => builder.RegisterFromAssemblyContaining<FireAndForgetScopeTests>());
		using var provider = services.BuildServiceProvider();

		using (var request = provider.CreateScope()) {
			var result = await request.ServiceProvider.GetRequiredService<IPublisher>()
				.PublishAsync(new LateEvent(), PublisherStrategy.FireAndForget);
			result.IsSuccess.Should().BeTrue();
		}
		signals.RequestEnded.SetResult();

		var (connection, wasOpen) = await signals.Handled.Task.WaitAsync(TimeSpan.FromSeconds(10));
		wasOpen.Should().BeTrue("the handler was still using it");
		await connection.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
	}

}
