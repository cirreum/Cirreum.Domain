namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// An operation runs only when a check written for that operation ran and passed. Application-wide
/// constraints and policies can refuse it, but cannot be what lets it run.
/// </summary>
public class OperationOwnCheckTests {

	[OfficeHours]
	public sealed record AttributedCommand : IAuthorizableOperation<string>;

	public sealed class AttributedCommandHandler : IOperationHandler<AttributedCommand, string> {
		public Task<Result<string>> HandleAsync(AttributedCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	/// <summary>Not an operation: a handler or endpoint checks it directly.</summary>
	public sealed record Invoice(string Number) : IAuthorizableObject;

	private static async Task<Result<string>> DispatchAsync(
		IOperation<string> operation,
		Action<IServiceCollection> configure) {

		var admin = TestUserState.CreateAuthenticated("admin-1", "Admin", [ApplicationRoles.AppAdminRole]);
		using var provider = AuthorizationTestHost.Build(admin, configure);
		using var scope = provider.CreateScope();
		return await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(operation);
	}

	private static void AddPolicy(IServiceCollection services, IPolicyAuthorizer policy) =>
		services.AddSingleton(policy);

	private static void AssertNothingProtectsIt(Result<string> result) {
		result.IsSuccess.Should().BeFalse("nothing written for this operation allowed it");
		result.Error.Should().BeOfType<InvalidOperationException>()
			.Which.Message.Should().Contain("no authorizers");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Application_wide_policy_does_not_let_an_unprotected_operation_run(bool applies) {
		var result = await DispatchAsync(new NakedOperation(), services =>
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies)));

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Constraint_does_not_let_an_unprotected_operation_run() {
		var result = await DispatchAsync(new NakedOperation(), services =>
			services.AddSingleton<IAuthorizationConstraint>(new ApplicationWideConstraint<OperationOwnCheckTests>()));

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Policy_for_an_attribute_the_operation_does_not_have_does_not_let_it_run() {
		var result = await DispatchAsync(new NakedOperation(), services =>
			AddPolicy(services, new OfficeHoursPolicy<OperationOwnCheckTests>()));

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Operation_protected_only_by_a_policy_attribute_runs_when_the_policy_allows_it() {
		var result = await DispatchAsync(new AttributedCommand(), services =>
			AddPolicy(services, new OfficeHoursPolicy<OperationOwnCheckTests>()));

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
	}

	[Fact]
	public async Task Operation_protected_only_by_a_policy_attribute_is_refused_when_the_policy_refuses() {
		var result = await DispatchAsync(new AttributedCommand(), services =>
			AddPolicy(services, new OfficeHoursPolicy<OperationOwnCheckTests>(allows: false)));

		result.Error.Should().BeOfType<ForbiddenAccessException>()
			.Which.Message.Should().Contain("office is closed");
	}

	[Fact]
	public async Task Attribute_without_a_policy_that_handles_it_protects_nothing() {
		var result = await DispatchAsync(new AttributedCommand(), services =>
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies: true)));

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Attribute_policy_for_another_kind_of_host_protects_nothing() {
		var result = await DispatchAsync(new AttributedCommand(), services =>
			AddPolicy(services, new OfficeHoursPolicy<OperationOwnCheckTests>(
				runtimeType: DomainRuntimeType.BlazorWasm)));

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Attribute_policy_that_does_not_apply_this_time_protects_nothing() {
		var result = await DispatchAsync(new AttributedCommand(), services => {
			AddPolicy(services, new OfficeHoursPolicy<OperationOwnCheckTests>(applies: false));
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies: true));
		});

		AssertNothingProtectsIt(result);
	}

	[Fact]
	public async Task Application_wide_policy_still_refuses_an_operation_its_authorizer_allows() {
		var result = await DispatchAsync(new AdminOnlyCommand(), services =>
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies: true, allows: false)));

		result.Error.Should().BeOfType<ForbiddenAccessException>();
	}

	[Fact]
	public async Task Constraint_still_refuses_an_operation_its_authorizer_allows() {
		var result = await DispatchAsync(new AdminOnlyCommand(), services =>
			services.AddSingleton<IAuthorizationConstraint>(
				new ApplicationWideConstraint<OperationOwnCheckTests>(allows: false)));

		result.Error.Should().BeOfType<ForbiddenAccessException>();
	}

	[Fact]
	public async Task Operation_with_its_own_authorizer_runs_beside_application_wide_checks() {
		var result = await DispatchAsync(new AdminOnlyCommand(), services => {
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies: true));
			services.AddSingleton<IAuthorizationConstraint>(new ApplicationWideConstraint<OperationOwnCheckTests>());
		});

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
	}

	[Fact]
	public async Task Object_checked_directly_needs_a_check_of_its_own_too() {
		var admin = TestUserState.CreateAuthenticated("admin-1", "Admin", [ApplicationRoles.AppAdminRole]);
		using var provider = AuthorizationTestHost.Build(admin, services =>
			AddPolicy(services, new ApplicationWidePolicy<OperationOwnCheckTests>(applies: true)));
		using var scope = provider.CreateScope();

		var result = await scope.ServiceProvider.GetRequiredService<IAuthorizationEvaluator>()
			.Evaluate(new Invoice("INV-1"));

		result.IsSuccess.Should().BeFalse();
		result.Error.Should().BeOfType<InvalidOperationException>();
	}

}
