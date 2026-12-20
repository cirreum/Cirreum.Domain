namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Conductor;
using Cirreum.Domain.Tests.AuthorizationPipeline;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;

public class DispatcherTests {

	public sealed record CovariantQuery : IOperation<string>;

	public sealed class CovariantQueryHandler : IOperationHandler<CovariantQuery, string> {
		public Task<Result<string>> HandleAsync(CovariantQuery operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("value"));
	}

	public sealed record FailingQuery(bool Cancels) : IOperation<string>;

	public sealed class FailingQueryHandler : IOperationHandler<FailingQuery, string> {
		public async Task<Result<string>> HandleAsync(FailingQuery operation, CancellationToken cancellationToken) {
			await Task.Yield();
			throw operation.Cancels ? new OperationCanceledException() : new InvalidOperationException("boom");
		}
	}

	public sealed record FailingCommand : IOperation;

	public sealed class FailingCommandHandler : IOperationHandler<FailingCommand> {
		public async Task<Result> HandleAsync(FailingCommand operation, CancellationToken cancellationToken) {
			await Task.Yield();
			throw new InvalidOperationException("boom");
		}
	}

	public sealed record NamedCommand(string Name) : IOperation<string>;

	public sealed class NameIsGivenValidator : AbstractValidator<NamedCommand> {
		public NameIsGivenValidator() {
			this.RuleFor(c => c.Name).NotEmpty().WithMessage("name is missing");
		}
	}

	public sealed class NameIsLongValidator : AbstractValidator<NamedCommand> {
		public NameIsLongValidator() {
			this.RuleFor(c => c.Name).MinimumLength(3).WithMessage("name is short");
		}
	}

	public sealed class NamedCommandHandler : IOperationHandler<NamedCommand, string> {
		public Task<Result<string>> HandleAsync(NamedCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success(operation.Name));
	}

	public sealed record TracedQuery(bool Nest) : IOperation<string>;

	public sealed class TracedQueryHandler(IDispatcher dispatcher) : IOperationHandler<TracedQuery, string> {
		public Task<Result<string>> HandleAsync(TracedQuery operation, CancellationToken cancellationToken)
			=> operation.Nest
				? dispatcher.DispatchAsync(new TracedQuery(false), cancellationToken)
				: Task.FromResult(Result<string>.Success("done"));
	}

	private sealed class RecordingIntercept(List<(string OperationId, string CorrelationId)> seen)
		: IIntercept<TracedQuery, string> {
		public Task<Result<string>> HandleAsync(
			OperationContext<TracedQuery> context,
			OperationHandlerDelegate<TracedQuery, string> next,
			CancellationToken cancellationToken) {
			seen.Add((context.OperationId, context.CorrelationId));
			return next(context, cancellationToken);
		}
	}

	/// <summary>Conductor on its own, with no intercepts.</summary>
	private static ServiceProvider BuildBare() {
		var services = new ServiceCollection();
		services.AddLogging();
		services.AddConductor(builder => builder.RegisterFromAssemblyContaining<DispatcherTests>());
		return services.BuildServiceProvider();
	}

	private static ServiceProvider BuildPipeline(Action<IServiceCollection>? configure = null) =>
		AuthorizationTestHost.Build(TestUserState.CreateAuthenticated("user-1", "User", []), configure);

	[Fact]
	public async Task Dispatch_by_a_base_result_type_leaves_later_dispatches_working() {
		using var provider = BuildPipeline();
		var dispatcher = provider.GetRequiredService<IDispatcher>();

		var asObject = await dispatcher.DispatchAsync((IOperation<object>)new CovariantQuery());
		var asString = await dispatcher.DispatchAsync(new CovariantQuery());

		asObject.Error!.Message.Should().Contain("No handler registered");
		asString.Value.Should().Be("value");
	}

	[Fact]
	public async Task Without_intercepts_an_async_handler_exception_is_a_failed_result() {
		using var provider = BuildBare();
		var dispatcher = provider.GetRequiredService<IDispatcher>();

		(await dispatcher.DispatchAsync(new FailingQuery(Cancels: false))).Error!.Message.Should().Be("boom");
		(await dispatcher.DispatchAsync(new FailingCommand())).Error!.Message.Should().Be("boom");
	}

	[Fact]
	public async Task Without_intercepts_cancellation_is_thrown() {
		using var provider = BuildBare();

		var act = () => provider.GetRequiredService<IDispatcher>().DispatchAsync(new FailingQuery(Cancels: true));

		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Every_validator_reports_its_failures_once() {
		using var provider = BuildPipeline();

		var result = await provider.GetRequiredService<IDispatcher>().DispatchAsync(new NamedCommand(""));

		result.Error.Should().BeOfType<ValidationException>()
			.Which.Errors.Select(e => e.ErrorMessage).Should().BeEquivalentTo("name is missing", "name is short");
	}

	[Fact]
	public async Task Nested_operations_share_the_requests_trace_id() {
		var seen = new List<(string OperationId, string CorrelationId)>();
		using var provider = BuildPipeline(services =>
			services.AddSingleton<IIntercept<TracedQuery, string>>(new RecordingIntercept(seen)));
		using var request = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();

		await provider.GetRequiredService<IDispatcher>().DispatchAsync(new TracedQuery(Nest: true));

		seen.Should().HaveCount(2);
		seen.Select(s => s.CorrelationId).Should().AllBe(request.TraceId.ToString());
		seen.Select(s => s.OperationId).Should().OnlyHaveUniqueItems();
	}

}
