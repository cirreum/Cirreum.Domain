namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// A handler can check something else through <see cref="IAuthorizationEvaluator"/> without losing its own
/// grant or its own caller. The caller may delete for company-1, and read for company-1 and company-2.
/// </summary>
public class DirectAuthorizationCheckTests {

	public enum Check { None, Awaited, Parallel, Refused, ForAnotherUser }

	public sealed record Seen(string[] Owners, string? CallerId, bool WasAutoStamped);

	[RequiresGrant("delete")]
	public sealed record DeleteReportCommand(Check Check) : IOwnerMutateOperation<Seen> {
		public string? OwnerId { get; set; }
	}

	[RequiresGrant("read")]
	public sealed record ReadReport : IOwnerSearchOperation<Seen> {
		public IReadOnlyList<string>? OwnerIds { get; set; }
	}

	[RequiresGrant("read")]
	public sealed record ReadOneReport(string? Owner) : IOwnerLookupOperation<Seen> {
		public string? OwnerId { get; set; } = Owner;
	}

	public sealed class DeleteReportCommandHandler(
		IAuthorizationEvaluator evaluator,
		IOperationGrantAccessor grants,
		IAuthorizationContextAccessor contexts
	) : IOperationHandler<DeleteReportCommand, Seen> {

		public async Task<Result<Seen>> HandleAsync(DeleteReportCommand operation, CancellationToken cancellationToken) {
			switch (operation.Check) {
				case Check.Awaited:
					var search = new ReadReport();
					(await evaluator.Evaluate(search, cancellationToken)).IsSuccess.Should().BeTrue();
					search.OwnerIds.Should().Equal("company-1", "company-2");
					break;
				case Check.Parallel:
					await Task.WhenAll(
						evaluator.Evaluate(new ReadReport(), cancellationToken).AsTask(),
						evaluator.Evaluate(new ReadReport(), cancellationToken).AsTask());
					break;
				case Check.Refused:
					(await evaluator.Evaluate(new ReadOneReport("company-3"), cancellationToken)).IsFailure.Should().BeTrue();
					break;
				case Check.ForAnotherUser:
					var other = TestUserState.CreateAuthenticated("user-2", "Other", [ApplicationRoles.AppAdminRole]);
					(await evaluator.Evaluate(new ReadReport(), other, cancellationToken)).IsSuccess.Should().BeTrue();
					break;
			}
			return Result<Seen>.Success(new Seen(
				[.. grants.Current.OwnerIds ?? []],
				contexts.Current?.UserState.Id,
				grants.OwnerWasAutoStamped));
		}

	}

	private sealed class GrantsByPermission<TScope> : IOperationGrantProvider {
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
		services => services.AddOperationGrants<GrantsByPermission<DirectAuthorizationCheckTests>>());

	[Theory]
	[InlineData(Check.None)]
	[InlineData(Check.Awaited)]
	[InlineData(Check.Parallel)]
	[InlineData(Check.Refused)]
	[InlineData(Check.ForAnotherUser)]
	public async Task Handler_keeps_its_own_grant_and_caller(Check check) {
		using var provider = Build();
		using var scope = provider.CreateScope();

		var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>()
			.DispatchAsync(new DeleteReportCommand(check));

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		result.Value!.Owners.Should().Equal("company-1");
		result.Value.CallerId.Should().Be("user-1");
		result.Value.WasAutoStamped.Should().BeTrue();
	}

	[Fact]
	public async Task Check_made_outside_an_operation_can_be_read_afterwards() {
		using var provider = Build();
		using var scope = provider.CreateScope();
		var evaluator = scope.ServiceProvider.GetRequiredService<IAuthorizationEvaluator>();

		(await evaluator.Evaluate(new DeleteReportCommand(Check.None))).IsSuccess.Should().BeTrue();
		(await evaluator.Evaluate(new ReadReport())).IsSuccess.Should().BeTrue();

		scope.ServiceProvider.GetRequiredService<IOperationGrantAccessor>()
			.Current.OwnerIds.Should().Equal("company-1", "company-2");
		scope.ServiceProvider.GetRequiredService<IAuthorizationContextAccessor>()
			.Current!.UserState.Id.Should().Be("user-1");
	}

}
