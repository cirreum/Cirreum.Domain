namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using FluentValidation.Results;

/// <summary>
/// Handles <see cref="OfficeHoursAttribute"/>.
/// Generic so that assembly scanning does not add it to every test host.
/// </summary>
internal sealed class OfficeHoursPolicy<TScope>(
	bool allows = true,
	bool applies = true,
	DomainRuntimeType runtimeType = DomainRuntimeType.WebApi
) : AttributePolicyAuthorizerBase<OfficeHoursAttribute> {

	public override string PolicyName => "OfficeHours";

	public override int Order => 1;

	public override DomainRuntimeType[] SupportedRuntimeTypes => [runtimeType];

	public override bool AppliesTo<TAuthorizableObject>(
		TAuthorizableObject authorizableObject,
		DomainRuntimeType runtimeType,
		DateTimeOffset timestamp) =>
		applies && base.AppliesTo(authorizableObject, runtimeType, timestamp);

	public override Task<ValidationResult> EvaluateAsync<TAuthorizableObject>(
		AuthorizationContext<TAuthorizableObject> context,
		CancellationToken cancellationToken = default) =>
		Task.FromResult(allows
			? new ValidationResult()
			: new ValidationResult([new ValidationFailure("OfficeHours", "The office is closed.")]));

}
