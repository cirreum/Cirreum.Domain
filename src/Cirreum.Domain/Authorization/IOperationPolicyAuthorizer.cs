namespace Cirreum.Authorization;

/// <summary>
/// A policy that an operation asks for by name, through an attribute. Unlike other policies, it counts as a
/// check written for that operation.
/// </summary>
internal interface IOperationPolicyAuthorizer : IPolicyAuthorizer {

	/// <summary>Whether <paramref name="authorizableType"/> has the attribute that this policy handles.</summary>
	bool IsRequestedBy(Type authorizableType);

}
