namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using FluentValidation.Results;

/// <summary>
/// A policy that covers the whole application, such as a maintenance mode check.
/// Generic so that assembly scanning does not add it to every test host.
/// </summary>
internal sealed class ApplicationWidePolicy<TScope>(bool applies, bool allows = true) : IPolicyAuthorizer {

	public string PolicyName => "ApplicationWide";

	public int Order => 1;

	public DomainRuntimeType[] SupportedRuntimeTypes => [DomainRuntimeType.WebApi];

	public bool AppliesTo<TAuthorizableObject>(
		TAuthorizableObject authorizableObject,
		DomainRuntimeType runtimeType,
		DateTimeOffset timestamp)
		where TAuthorizableObject : notnull, IAuthorizableObject => applies;

	public Task<ValidationResult> EvaluateAsync<TAuthorizableObject>(
		AuthorizationContext<TAuthorizableObject> context,
		CancellationToken cancellationToken = default)
		where TAuthorizableObject : notnull, IAuthorizableObject =>
		Task.FromResult(allows
			? new ValidationResult()
			: new ValidationResult([new ValidationFailure("Policy", "Refused by the application-wide policy.")]));

}
