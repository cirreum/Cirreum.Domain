namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>One class may handle several operations, and several events.</summary>
public class HandlerRegistrationTests {

	public sealed record FirstQuery : IOperation<string>;
	public sealed record SecondQuery : IOperation<string>;
	public sealed record FirstCommand : IOperation;
	public sealed record SecondCommand : IOperation;

	public sealed class ManyOperationsHandler :
		IOperationHandler<FirstQuery, string>,
		IOperationHandler<SecondQuery, string>,
		IOperationHandler<FirstCommand>,
		IOperationHandler<SecondCommand> {

		public Task<Result<string>> HandleAsync(FirstQuery operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("first"));

		public Task<Result<string>> HandleAsync(SecondQuery operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("second"));

		public Task<Result> HandleAsync(FirstCommand operation, CancellationToken cancellationToken)
			=> Result.SuccessTask;

		public Task<Result> HandleAsync(SecondCommand operation, CancellationToken cancellationToken)
			=> Result.SuccessTask;

	}

	public sealed record FirstEvent : IDomainEvent;
	public sealed record SecondEvent : IDomainEvent;

	public sealed class ManyEventsHandler(List<string> seen)
		: IDomainEventHandler<FirstEvent>, IDomainEventHandler<SecondEvent> {

		public Task HandleAsync(FirstEvent domainEvent, CancellationToken cancellationToken = default) {
			seen.Add("first");
			return Task.CompletedTask;
		}

		public Task HandleAsync(SecondEvent domainEvent, CancellationToken cancellationToken = default) {
			seen.Add("second");
			return Task.CompletedTask;
		}

	}

	private static ServiceProvider Build(List<string>? seen = null) {
		var services = new ServiceCollection();
		services.AddLogging();
		services.AddSingleton(seen ?? []);
		services.AddConductor(builder => builder.RegisterFromAssemblyContaining<HandlerRegistrationTests>());
		return services.BuildServiceProvider();
	}

	[Fact]
	public async Task Every_operation_reaches_its_handler() {
		using var provider = Build();
		var dispatcher = provider.GetRequiredService<IDispatcher>();

		(await dispatcher.DispatchAsync(new FirstQuery())).Value.Should().Be("first");
		(await dispatcher.DispatchAsync(new SecondQuery())).Value.Should().Be("second");
		(await dispatcher.DispatchAsync(new FirstCommand())).IsSuccess.Should().BeTrue();
		(await dispatcher.DispatchAsync(new SecondCommand())).IsSuccess.Should().BeTrue();
	}

	[Fact]
	public async Task Every_event_reaches_its_handler_once() {
		var seen = new List<string>();
		using var provider = Build(seen);
		var publisher = provider.GetRequiredService<IPublisher>();

		await publisher.PublishAsync(new FirstEvent());
		await publisher.PublishAsync(new SecondEvent());

		seen.Should().Equal("first", "second");
	}

}
