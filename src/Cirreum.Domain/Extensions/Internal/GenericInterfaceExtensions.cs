namespace Cirreum.Extensions.Internal;

internal static class GenericInterfaceExtensions {

	extension(Type type) {

		/// <summary>
		/// Every closed form of <paramref name="openGenericType"/> that the type implements.
		/// </summary>
		public IEnumerable<Type> GetMatchingGenericInterfaces(Type openGenericType) =>
			type.GetInterfaces()
				.Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == openGenericType);

	}

}
