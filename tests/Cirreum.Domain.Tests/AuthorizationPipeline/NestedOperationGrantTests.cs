namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// A handler checks what it fetched against its own operation's grant, whatever else is dispatched in
/// the same request. The caller may delete for company-1, and read for company-1 and company-2.
/// </summary>
public class NestedOperationGrantTests {

	public enum Nested { None, Awaited, Parallel }

	[RequiresGrant("delete")]
	public sealed record DeletableQuery(Nested Nested) : IOwnerLookupOperation<bool> {
		public string? OwnerId { get; set; }
	}

	[RequiresGrant("read")]
	public sealed record ReadableQuery : IOwnerLookupOperation<bool> {
		public string? OwnerId { get; set; }
	}

	[RequiresGrant("delete")]
	public sealed record StampedCommand(string? Owner) : IOwnerMutateOperation<bool> {
		public string? OwnerId { get; set; } = Owner;
	}

	public sealed class DeletableQueryHandler(IDispatcher dispatcher, IOperationGrantAccessor grants)
		: IOperationHandler<DeletableQuery, bool> {

		public async Task<Result<bool>> HandleAsync(DeletableQuery operation, CancellationToken cancellationToken) {
			if (operation.Nested is Nested.Awaited) {
				await dispatcher.DispatchAsync(new ReadableQuery(), cancellationToken);
			}
			if (operation.Nested is Nested.Parallel) {
				await Task.WhenAll(
					dispatcher.DispatchAsync(new ReadableQuery(), cancellationToken),
					dispatcher.DispatchAsync(new ReadableQuery(), cancellationToken));
			}
			return Result<bool>.Success(grants.Current.Contains("company-2"));
		}

	}

	public sealed class ReadableQueryHandler(IOperationGrantAccessor grants) : IOperationHandler<ReadableQuery, bool> {
		public async Task<Result<bool>> HandleAsync(ReadableQuery operation, CancellationToken cancellationToken) {
			await Task.Yield();
			return Result<bool>.Success(grants.Current.Contains("company-2"));
		}
	}

	/// <summary>Returns whether the framework filled in its owner.</summary>
	public sealed class StampedCommandHandler(IOperationGrantAccessor grants) : IOperationHandler<StampedCommand, bool> {
		public Task<Result<bool>> HandleAsync(StampedCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<bool>.Success(grants.OwnerWasAutoStamped));
	}

	private sealed class GrantsByPermission<T> : IOperationGrantProvider {
		public ValueTask<OperationGrantResult> ResolveGrantsAsync<TAuthorizableObject>(
			AuthorizationContext<TAuthorizableObject> context,
			CancellationToken cancellationToken)
			where TAuthorizableObject : IAuthorizableObject {
			string[] owners = context.RequiredGrants[0].Operation == "read"
				? ["company-1", "company-2"]
				: ["company-1"];
			return new(new OperationGrantResult(owners));
		}
	}

	private static ServiceProvider Build() => AuthorizationTestHost.Build(
		TestUserState.CreateAuthenticated("user-1", "User", [ApplicationRoles.AppUserRole]),
		services => services.AddOperationGrants<GrantsByPermission<NestedOperationGrantTests>>());

	[Theory]
	[InlineData(Nested.None)]
	[InlineData(Nested.Awaited)]
	[InlineData(Nested.Parallel)]
	public async Task Handler_sees_its_own_grant(Nested nested) {
		using var provider = Build();
		using var scope = provider.CreateScope();

		var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>()
			.DispatchAsync(new DeletableQuery(nested));

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		result.Value.Should().BeFalse("the caller may not delete for company-2");
	}

	[Fact]
	public async Task Operations_dispatched_side_by_side_see_their_own_grants() {
		using var provider = Build();
		using var scope = provider.CreateScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

		var readable = dispatcher.DispatchAsync(new ReadableQuery());
		var deletable = dispatcher.DispatchAsync(new DeletableQuery(Nested.None));

		(await readable).Value.Should().BeTrue();
		(await deletable).Value.Should().BeFalse();
	}

	[Fact]
	public async Task Owner_was_auto_stamped_describes_the_operation_that_reads_it() {
		using var provider = Build();
		using var scope = provider.CreateScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

		var stamped = await dispatcher.DispatchAsync(new StampedCommand(null));
		var named = await dispatcher.DispatchAsync(new StampedCommand("company-1"));

		stamped.Value.Should().BeTrue();
		named.Value.Should().BeFalse();
	}

	[Fact]
	public async Task Grant_of_the_last_operation_stays_readable_after_the_dispatch() {
		using var provider = Build();
		using var scope = provider.CreateScope();

		await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(new ReadableQuery());

		scope.ServiceProvider.GetRequiredService<IOperationGrantAccessor>()
			.Current.OwnerIds.Should().Equal("company-1", "company-2");
	}

	[Fact]
	public async Task Direct_evaluation_outside_a_dispatch_sets_the_grant() {
		using var provider = Build();
		using var scope = provider.CreateScope();

		var result = await scope.ServiceProvider.GetRequiredService<IAuthorizationEvaluator>()
			.Evaluate(new ReadableQuery());

		result.IsSuccess.Should().BeTrue();
		scope.ServiceProvider.GetRequiredService<IOperationGrantAccessor>()
			.Current.OwnerIds.Should().Equal("company-1", "company-2");
	}

}
