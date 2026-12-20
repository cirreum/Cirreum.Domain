namespace Cirreum.Authorization;

using Cirreum.Authorization.Operations;

/// <summary>
/// Default scoped holder for <see cref="AuthorizationContext"/>. Backed by a single field.
/// </summary>
sealed class DefaultAuthorizationContextAccessor : IAuthorizationContextAccessor {

	private readonly OperationLocal<OperationState> _operation = new();

	public AuthorizationContext? Current => this._operation.Current.Context;

	public void Set(AuthorizationContext context) {
		ArgumentNullException.ThrowIfNull(context);
		this._operation.Current.Context = context;
	}

	/// <inheritdoc cref="OperationLocal{TState}.BeginOperation"/>
	internal void BeginOperation() => this._operation.BeginOperation();

	/// <inheritdoc cref="OperationLocal{TState}.BeginCheck"/>
	internal void BeginCheck() => this._operation.BeginCheck();

	private sealed class OperationState {
		public AuthorizationContext? Context { get; set; }
	}

}
