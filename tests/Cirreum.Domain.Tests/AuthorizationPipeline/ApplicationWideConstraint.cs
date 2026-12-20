namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using FluentValidation.Results;

/// <summary>
/// A constraint that passes or refuses everything.
/// Generic so that assembly scanning does not add it to every test host.
/// </summary>
internal sealed class ApplicationWideConstraint<TScope>(bool allows = true) : IAuthorizationConstraint {

	public Task<ValidationResult> EvaluateAsync<TAuthorizableObject>(
		AuthorizationContext<TAuthorizableObject> context,
		CancellationToken cancellationToken = default)
		where TAuthorizableObject : notnull, IAuthorizableObject =>
		Task.FromResult(allows
			? new ValidationResult()
			: new ValidationResult([new ValidationFailure("Constraint", "Refused by the constraint.")]));

}
