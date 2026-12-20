namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Without a grant provider nobody can say what a caller owns, so an owner-scoped operation is refused.
/// A self-scoped one needs no grant to recognize the caller's own record.
/// </summary>
public class MissingGrantProviderTests {

	private const string CallerId = "user-1";

	[RequiresGrant("write")]
	public sealed record OwnedAndAuthorizedCommand : IOwnerMutateOperation<string> {
		public string? OwnerId { get; set; }
	}

	public sealed class OwnedAndAuthorizedCommandAuthorizer : AuthorizerBase<OwnedAndAuthorizedCommand> {
		public OwnedAndAuthorizedCommandAuthorizer() {
			this.HasRole(ApplicationRoles.AppUserRole);
		}
	}

	public sealed class OwnedAndAuthorizedCommandHandler : IOperationHandler<OwnedAndAuthorizedCommand, string> {
		public Task<Result<string>> HandleAsync(OwnedAndAuthorizedCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	[RequiresGrant("read")]
	public sealed record SearchWidgetsQuery : IOwnerSearchOperation<string> {
		public IReadOnlyList<string>? OwnerIds { get; set; }
	}

	public sealed class SearchWidgetsQueryHandler : IOperationHandler<SearchWidgetsQuery, string> {
		public Task<Result<string>> HandleAsync(SearchWidgetsQuery operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	public sealed record RenameSelfCommand : ISelfMutateOperation<string> {
		public string? Id { get; set; }
	}

	public sealed class RenameSelfCommandAuthorizer : AuthorizerBase<RenameSelfCommand> {
		public RenameSelfCommandAuthorizer() {
			this.HasRole(ApplicationRoles.AppUserRole);
		}
	}

	public sealed class RenameSelfCommandHandler : IOperationHandler<RenameSelfCommand, string> {
		public Task<Result<string>> HandleAsync(RenameSelfCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success(operation.Id ?? "id-was-null"));
	}

	/// <summary>Lets administrators through, so a self-scoped operation can reach another user's record.</summary>
	private sealed class AdministratorsBypass<TScope> : IOperationGrantProvider {

		public ValueTask<bool> ShouldBypassAsync<TAuthorizableObject>(
			AuthorizationContext<TAuthorizableObject> context,
			CancellationToken cancellationToken)
			where TAuthorizableObject : IAuthorizableObject =>
			new(context.Profile.IsInRole(ApplicationRoles.AppAdminRole));

		public ValueTask<OperationGrantResult> ResolveGrantsAsync<TAuthorizableObject>(
			AuthorizationContext<TAuthorizableObject> context,
			CancellationToken cancellationToken)
			where TAuthorizableObject : IAuthorizableObject => new(new OperationGrantResult([]));

	}

	private static async Task<Result<string>> DispatchAsync(
		IOperation<string> operation,
		bool administrator = false,
		Action<IServiceCollection>? configure = null) {

		var caller = TestUserState.CreateAuthenticated(CallerId, "User",
			[administrator ? ApplicationRoles.AppAdminRole : ApplicationRoles.AppUserRole]);
		using var provider = AuthorizationTestHost.Build(caller, configure, withGrants: false);
		using var scope = provider.CreateScope();
		return await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(operation);
	}

	public static TheoryData<IOperation<string>> OwnerScoped => [
		new WriteWidgetCommand { OwnerId = "company-2" },
		new WriteWidgetCommand(),
		new ReadWidgetQuery { OwnerId = "company-2" },
		new SearchWidgetsQuery(),
		new OwnedAndAuthorizedCommand { OwnerId = "company-2" }
	];

	[Theory]
	[MemberData(nameof(OwnerScoped))]
	public async Task Owner_scoped_operation_is_refused(IOperation<string> operation) {
		var result = await DispatchAsync(operation);

		result.IsSuccess.Should().BeFalse("no grant was checked");
		result.Error.Should().BeOfType<InvalidOperationException>()
			.Which.Message.Should().Contain("grant provider");
	}

	[Theory]
	[MemberData(nameof(OwnerScoped))]
	public async Task Owner_scoped_operation_is_refused_beside_an_application_wide_policy(IOperation<string> operation) {
		var result = await DispatchAsync(operation, configure: services =>
			services.AddSingleton<IPolicyAuthorizer>(
				new ApplicationWidePolicy<MissingGrantProviderTests>(applies: true)));

		result.IsSuccess.Should().BeFalse("no grant was checked");
	}

	[Theory]
	[InlineData(CallerId)]
	[InlineData(null)]
	public async Task Self_scoped_operation_on_the_callers_own_record_runs(string? id) {
		var result = await DispatchAsync(new ReadOwnProfileQuery { Id = id });

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		result.Value.Should().Be(CallerId);
	}

	[Theory]
	[InlineData("user-2", false)]
	[InlineData("USER-1", false)]
	[InlineData("user-2", true)]
	public async Task Self_scoped_operation_on_another_record_is_refused(string id, bool administrator) {
		var result = await DispatchAsync(new ReadOwnProfileQuery { Id = id }, administrator);

		result.IsSuccess.Should().BeFalse("without a provider, nobody may act on another user's record");
		result.Error.Should().BeOfType<ForbiddenAccessException>();
	}

	[Fact]
	public async Task Self_scoped_operation_with_an_authorizer_still_checks_the_identity() {
		var own = await DispatchAsync(new RenameSelfCommand { Id = CallerId });
		var other = await DispatchAsync(new RenameSelfCommand { Id = "user-2" });

		own.IsSuccess.Should().BeTrue("dispatch failed with: {0}", own.Error?.ToString() ?? "<no error>");
		other.IsSuccess.Should().BeFalse();
		other.Error.Should().BeOfType<ForbiddenAccessException>();
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public async Task Provider_can_still_let_an_administrator_act_on_another_record(bool administrator, bool allowed) {
		var result = await DispatchAsync(new ReadOwnProfileQuery { Id = "user-2" }, administrator, services =>
			services.AddOperationGrants<AdministratorsBypass<MissingGrantProviderTests>>());

		result.IsSuccess.Should().Be(allowed);
	}

}
