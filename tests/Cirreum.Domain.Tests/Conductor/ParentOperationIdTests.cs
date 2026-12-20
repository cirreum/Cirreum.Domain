namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Conductor;
using Cirreum.Domain.Tests.AuthorizationPipeline;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;

/// <summary>
/// An operation's context names the operation that dispatched it. No trace is recorded in these tests, so
/// the id cannot come from an activity.
/// </summary>
public class ParentOperationIdTests {

	public sealed record Seen(string Name, string OperationId, string? ParentOperationId);

	public sealed class OperationLog : ConcurrentQueue<Seen> {
		public Seen this[string name] => this.Single(seen => seen.Name == name);
	}

	/// <param name="Name">Identifies the operation in the log.</param>
	/// <param name="Children">Dispatched by the handler.</param>
	/// <param name="Parallel">Whether the children run side by side.</param>
	/// <param name="Throws">Whether the handler throws when its children are done.</param>
	public sealed record StepCommand(
		string Name,
		StepCommand[] Children,
		bool Parallel = false,
		bool Throws = false) : IOperation<string>;

	public sealed class StepCommandHandler(IDispatcher dispatcher) : IOperationHandler<StepCommand, string> {
		public async Task<Result<string>> HandleAsync(StepCommand operation, CancellationToken cancellationToken) {
			await Task.Yield();
			if (operation.Parallel) {
				await Task.WhenAll(operation.Children.Select(child => dispatcher.DispatchAsync(child, cancellationToken)));
			} else {
				foreach (var child in operation.Children) {
					await dispatcher.DispatchAsync(child, cancellationToken);
				}
			}
			return operation.Throws
				? throw new InvalidOperationException("failed")
				: Result<string>.Success(operation.Name);
		}
	}

	private sealed class Recorder<TOperation, TResultValue>(OperationLog log) : IIntercept<TOperation, TResultValue>
		where TOperation : notnull {
		public Task<Result<TResultValue>> HandleAsync(
			OperationContext<TOperation> context,
			OperationHandlerDelegate<TOperation, TResultValue> next,
			CancellationToken cancellationToken) {
			if (context.Operation is StepCommand step) {
				log.Enqueue(new Seen(step.Name, context.OperationId, context.ParentOperationId));
			}
			return next(context, cancellationToken);
		}
	}

	private static async Task<OperationLog> RunAsync(params StepCommand[] steps) {
		var log = new OperationLog();
		using var provider = AuthorizationTestHost.Build(
			TestUserState.CreateAuthenticated("user-1", "User", []),
			services => services
				.AddSingleton(log)
				.AddTransient(typeof(IIntercept<,>), typeof(Recorder<,>)));
		using var scope = provider.CreateScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
		foreach (var step in steps) {
			await dispatcher.DispatchAsync(step);
		}
		return log;
	}

	[Fact]
	public async Task Outermost_operations_have_no_parent() {
		var log = await RunAsync(new StepCommand("first", []), new StepCommand("second", []));

		log["first"].ParentOperationId.Should().BeNull();
		log["second"].ParentOperationId.Should().BeNull("the first operation had ended");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Nested_operations_name_the_one_that_dispatched_them(bool parallel) {
		var log = await RunAsync(new StepCommand("root", [
			new StepCommand("left", [new StepCommand("left-child", [])]),
			new StepCommand("right", [new StepCommand("right-child", [])])
		], parallel));

		log["left"].ParentOperationId.Should().Be(log["root"].OperationId);
		log["right"].ParentOperationId.Should().Be(log["root"].OperationId);
		log["left-child"].ParentOperationId.Should().Be(log["left"].OperationId);
		log["right-child"].ParentOperationId.Should().Be(log["right"].OperationId);
		log.Select(seen => seen.OperationId).Should().OnlyHaveUniqueItems();
	}

	[Fact]
	public async Task Failed_operation_is_not_left_behind_as_the_parent() {
		var log = await RunAsync(
			new StepCommand("root", [new StepCommand("failing", [], Throws: true), new StepCommand("next", [])]),
			new StepCommand("later", []));

		log["next"].ParentOperationId.Should().Be(log["root"].OperationId);
		log["later"].ParentOperationId.Should().BeNull();
	}

}
