namespace Cirreum.Authorization.Operations;

using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Cirreum.Extensions;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Finds, when the application starts, the authorizable operations that the evaluator would refuse every
/// time, and the authorizers that it cannot run.
/// </summary>
/// <remarks>
/// Only operations that this application handles are checked. A client often shares the server's domain, and
/// cannot run the operations that it only sends.
/// </remarks>
internal static class AuthorizationStartupValidator {

	/// <summary>
	/// Returns a description of each problem. Empty when there is none.
	/// </summary>
	/// <param name="availableTypes">The distinct types discovered in the scanned assemblies.</param>
	/// <param name="services">The registrations, after authorizers, policies and grants were added.</param>
	internal static List<string> FindProblems(IEnumerable<Type> availableTypes, IServiceCollection services) {

		var handledOperations = availableTypes
			.Where(type => type.IsConcreteClass())
			.SelectMany(type => type.GetInterfaces())
			.Where(IsHandlerInterface)
			.Select(handler => handler.GenericTypeArguments[0])
			.Where(operation => typeof(IAuthorizableOperationBase).IsAssignableFrom(operation))
			.Distinct()
			.OrderBy(operation => operation.FullName, StringComparer.Ordinal)
			.ToList();

		var authorizers = services
			.Where(service => !service.IsKeyedService
				&& service.ServiceType.IsGenericType
				&& service.ServiceType.GetGenericTypeDefinition() == typeof(IAuthorizer<>))
			.ToLookup(
				service => service.ServiceType.GenericTypeArguments[0],
				GetImplementationType);

		var policyAttributes = services
			.Where(service => !service.IsKeyedService && service.ServiceType == typeof(IPolicyAuthorizer))
			.Select(service => GetBaseTypeArgument(GetImplementationType(service), typeof(AttributePolicyAuthorizerBase<>)))
			.OfType<Type>()
			.ToHashSet();

		var hasGrantProvider = services.Any(service => service.ServiceType == typeof(IOperationGrantFactory));

		var problems = new List<string>();

		foreach (var operation in handledOperations) {
			if (OperationGrantEvaluator.IsOwnerScoped(operation)) {
				if (!hasGrantProvider) {
					problems.Add($"{operation.FullName} is owner-scoped, and no grant provider is registered.");
				}
			} else if (!OperationGrantEvaluator.IsSelfScoped(operation)
				&& !authorizers.Contains(operation)
				&& !policyAttributes.Any(attribute => operation.IsDefined(attribute, inherit: true))) {
				problems.Add(
					$"{operation.FullName} has no authorizer, grant interface or policy attribute. "
					+ "Constraints and application-wide policies do not count.");
			}
		}

		foreach (var registered in authorizers) {
			var target = registered.Key;
			if (typeof(IAuthorizableOperationBase).IsAssignableFrom(target) && !handledOperations.Contains(target)) {
				continue;
			}

			problems.AddRange(registered
				.Where(type => type.IsConcreteClass() && GetBaseTypeArgument(type, typeof(AuthorizerBase<>)) != target)
				.Select(type => $"{type.FullName} must derive from AuthorizerBase<{target.Name}> to authorize it."));

			if (registered.Count() > 1) {
				problems.Add(
					$"{target.FullName} has more than one authorizer: "
					+ $"{string.Join(", ", registered.Select(type => type.Name))}.");
			}
		}

		return problems;
	}

	private static bool IsHandlerInterface(Type type) =>
		type.IsGenericType
		&& type.GetGenericTypeDefinition() is var definition
		&& (definition == typeof(IOperationHandler<>) || definition == typeof(IOperationHandler<,>));

	/// <summary>A factory's declared return type is the best that is known before it runs.</summary>
	private static Type GetImplementationType(ServiceDescriptor service) =>
		service.ImplementationType
		?? service.ImplementationInstance?.GetType()
		?? service.ImplementationFactory!.Method.ReturnType;

	private static Type? GetBaseTypeArgument(Type type, Type openGenericBase) {
		for (var current = type; current is not null; current = current.BaseType) {
			if (current.IsGenericType && current.GetGenericTypeDefinition() == openGenericBase) {
				return current.GenericTypeArguments[0];
			}
		}
		return null;
	}

}
