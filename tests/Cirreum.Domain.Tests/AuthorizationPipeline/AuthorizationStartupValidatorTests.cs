namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Cirreum.Logging.Deferred;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

public class AuthorizationStartupValidatorTests {

	[OfficeHours]
	public sealed record AttributedOperation : IAuthorizableOperation<string>;

	public sealed record Invoice : IAuthorizableObject;

	// Generic types are not found by assembly scanning, so they do not affect other tests.

	private sealed class HandlerOf<TOperation> : IOperationHandler<TOperation, string>
		where TOperation : IOperation<string> {
		public Task<Result<string>> HandleAsync(TOperation operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	private sealed class AuthorizerOf<T> : AuthorizerBase<T> where T : IAuthorizableObject;

	private sealed class SecondAuthorizerOf<T> : AuthorizerBase<T> where T : IAuthorizableObject;

	private sealed class AuthorizerWithoutBase<T> : IAuthorizer<T> where T : IAuthorizableObject;

	private sealed class AuthorizerOfTwo<T, TOther> : AuthorizerBase<T>, IAuthorizer<TOther>
		where T : IAuthorizableObject
		where TOther : IAuthorizableObject;

	private static List<string> Find(Type[] types, Action<IServiceCollection>? configure = null) {
		var services = new ServiceCollection();
		configure?.Invoke(services);
		return AuthorizationStartupValidator.FindProblems(types, services);
	}

	private static Type Handler<TOperation>() where TOperation : IOperation<string> => typeof(HandlerOf<TOperation>);

	[Fact]
	public void Operation_without_a_check_is_reported() {
		Find([Handler<NakedOperation>()])
			.Should().ContainSingle().Which.Should().Contain(nameof(NakedOperation));
	}

	[Fact]
	public void Constraints_and_application_wide_policies_do_not_hide_it() {
		var problems = Find([Handler<NakedOperation>()], services => services
			.AddSingleton<IAuthorizationConstraint>(new ApplicationWideConstraint<AuthorizationStartupValidatorTests>())
			.AddSingleton<IPolicyAuthorizer>(new ApplicationWidePolicy<AuthorizationStartupValidatorTests>(applies: true)));

		problems.Should().ContainSingle().Which.Should().Contain(nameof(NakedOperation));
	}

	[Fact]
	public void Every_problem_is_reported() {
		Find([Handler<NakedOperation>(), Handler<AttributedOperation>(), Handler<WriteWidgetCommand>()])
			.Should().HaveCount(3);
	}

	[Fact]
	public void Operation_that_this_application_only_sends_is_not_reported() {
		Find([typeof(NakedOperation), typeof(WriteWidgetCommand)]).Should().BeEmpty();
	}

	[Fact]
	public void Operation_that_is_not_authorizable_is_not_reported() {
		Find([Handler<PlainOperation>()]).Should().BeEmpty();
	}

	[Fact]
	public void Operation_with_an_authorizer_is_not_reported() {
		Find([Handler<AdminOnlyCommand>()], services =>
			services.AddTransient<IAuthorizer<AdminOnlyCommand>, AdminOnlyCommandAuthorizer>())
			.Should().BeEmpty();
	}

	[Fact]
	public void Authorizer_registered_through_a_factory_is_accepted() {
		Find([Handler<AdminOnlyCommand>()], services =>
			services.AddTransient<IAuthorizer<AdminOnlyCommand>>(_ => new AdminOnlyCommandAuthorizer()))
			.Should().BeEmpty();
	}

	[Fact]
	public void Operation_with_a_policy_attribute_needs_the_policy_that_handles_it() {
		Find([Handler<AttributedOperation>()])
			.Should().ContainSingle().Which.Should().Contain(nameof(AttributedOperation));

		Find([Handler<AttributedOperation>()], services =>
			services.AddSingleton<IPolicyAuthorizer>(new OfficeHoursPolicy<AuthorizationStartupValidatorTests>()))
			.Should().BeEmpty();
	}

	[Fact]
	public void Owner_scoped_operation_needs_a_grant_provider_even_with_an_authorizer() {
		Type[] types = [Handler<WriteWidgetCommand>()];

		Find(types, services =>
			services.AddTransient<IAuthorizer<WriteWidgetCommand>, AuthorizerOf<WriteWidgetCommand>>())
			.Should().ContainSingle().Which.Should().Contain("grant provider");

		Find(types, services => services.AddOperationGrants<TestGrantProvider>()).Should().BeEmpty();
	}

	[Fact]
	public void Self_scoped_operation_needs_no_grant_provider() {
		Find([Handler<ReadOwnProfileQuery>()]).Should().BeEmpty();
	}

	[Fact]
	public void Authorizer_without_the_base_class_is_reported() {
		Find([Handler<AdminOnlyCommand>()], services =>
			services.AddTransient<IAuthorizer<AdminOnlyCommand>, AuthorizerWithoutBase<AdminOnlyCommand>>())
			.Should().ContainSingle().Which.Should().Contain("must derive from AuthorizerBase<AdminOnlyCommand>");
	}

	[Fact]
	public void Authorizer_that_names_a_second_type_is_reported_for_that_type() {
		Find([Handler<AdminOnlyCommand>(), Handler<NakedOperation>()], services => services
			.AddTransient<IAuthorizer<AdminOnlyCommand>, AuthorizerOfTwo<AdminOnlyCommand, NakedOperation>>()
			.AddTransient<IAuthorizer<NakedOperation>, AuthorizerOfTwo<AdminOnlyCommand, NakedOperation>>())
			.Should().ContainSingle().Which.Should().Contain("must derive from AuthorizerBase<NakedOperation>");
	}

	[Fact]
	public void Two_authorizers_for_one_operation_are_reported() {
		Find([Handler<AdminOnlyCommand>()], services => services
			.AddTransient<IAuthorizer<AdminOnlyCommand>, AuthorizerOf<AdminOnlyCommand>>()
			.AddTransient<IAuthorizer<AdminOnlyCommand>, SecondAuthorizerOf<AdminOnlyCommand>>())
			.Should().ContainSingle().Which.Should().Contain("more than one authorizer");
	}

	[Fact]
	public void Broken_authorizer_is_reported_unless_its_operation_is_only_sent() {
		Find([], services =>
			services.AddTransient<IAuthorizer<AdminOnlyCommand>, AuthorizerWithoutBase<AdminOnlyCommand>>())
			.Should().BeEmpty();

		// Nothing tells where an object that is not an operation is checked.
		Find([], services =>
			services.AddTransient<IAuthorizer<Invoice>, AuthorizerWithoutBase<Invoice>>())
			.Should().ContainSingle().Which.Should().Contain("must derive from AuthorizerBase<Invoice>");
	}

	[Fact]
	public void Registering_the_domain_services_reports_the_problems_as_an_error() {
		// This assembly handles an operation that has no check, and owner-scoped ones.
		using var provider = AuthorizationTestHost.Build(
			TestUserState.CreateAuthenticated("user-1", "User", []), withGrants: false);

		var errors = Logger.GetAll(LogLevel.Error).Select(entry => entry.Message).ToList();

		errors.Should().Contain(message => message.Contains(nameof(NakedOperation)));
		errors.Should().Contain(message => message.Contains(nameof(WriteWidgetCommand)));
	}

}
