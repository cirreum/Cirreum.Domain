namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// An authorizer that cannot be run refuses its operation, whatever else allows it.
/// </summary>
public class AuthorizerRegistrationTests {

	/// <summary>Generic so that assembly scanning does not add it to every test host.</summary>
	private sealed class AuthorizerWithoutBase<T> : IAuthorizer<T> where T : IAuthorizableObject;

	private sealed class AllowingAuthorizer<T> : AuthorizerBase<T> where T : IAuthorizableObject;

	private static async Task<Result<string>> DispatchAsync(
		IOperation<string> operation,
		Action<IServiceCollection> configure) {

		var caller = TestUserState.CreateAuthenticated(
			TestGrantProvider.GrantedUserId, "Granted", [ApplicationRoles.AppAdminRole]);
		using var provider = AuthorizationTestHost.Build(caller, configure);
		using var scope = provider.CreateScope();
		return await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(operation);
	}

	[Fact]
	public async Task Authorizer_without_the_base_class_refuses_the_operation() {
		var result = await DispatchAsync(new NakedOperation(), services =>
			services.AddTransient<IAuthorizer<NakedOperation>, AuthorizerWithoutBase<NakedOperation>>());

		result.IsSuccess.Should().BeFalse();
		result.Error.Should().BeOfType<InvalidOperationException>()
			.Which.Message.Should().Contain("must derive from AuthorizerBase<NakedOperation>");
	}

	[Fact]
	public async Task Authorizer_without_the_base_class_refuses_an_operation_that_its_grant_allows() {
		var result = await DispatchAsync(new WriteWidgetCommand(), services =>
			services.AddTransient<IAuthorizer<WriteWidgetCommand>, AuthorizerWithoutBase<WriteWidgetCommand>>());

		result.IsSuccess.Should().BeFalse("a check that somebody wrote was not run");
	}

	[Fact]
	public async Task Two_authorizers_refuse_the_operation() {
		var result = await DispatchAsync(new AdminOnlyCommand(), services =>
			services.AddTransient<IAuthorizer<AdminOnlyCommand>, AllowingAuthorizer<AdminOnlyCommand>>());

		result.IsSuccess.Should().BeFalse();
		result.Error.Should().BeOfType<InvalidOperationException>()
			.Which.Message.Should().Contain("Multiple");
	}

	[Fact]
	public async Task Grant_and_authorizer_must_both_allow_the_operation() {
		var allowed = await DispatchAsync(new WriteWidgetCommand(), services =>
			services.AddTransient<IAuthorizer<WriteWidgetCommand>, AllowingAuthorizer<WriteWidgetCommand>>());
		var ungranted = await DispatchAsync(new WriteWidgetCommand { OwnerId = "company-2" }, services =>
			services.AddTransient<IAuthorizer<WriteWidgetCommand>, AllowingAuthorizer<WriteWidgetCommand>>());

		allowed.IsSuccess.Should().BeTrue("dispatch failed with: {0}", allowed.Error?.ToString() ?? "<no error>");
		ungranted.Error.Should().BeOfType<ForbiddenAccessException>();
	}

}
