namespace Cirreum.Authorization.Operations.Grants;

/// <summary>
/// Default scoped holder for <see cref="OperationGrant"/> and Stage 1 outcome signals.
/// </summary>
/// <remarks>
/// <para>
/// A grant encodes the permissions of one operation, so each dispatched operation has its own
/// state. One that a handler dispatches, or that runs beside it, cannot replace the grant the
/// handler checks against.
/// </para>
/// <para>
/// Outside a dispatch, the accessor holds the state of the last operation dispatched from there, or
/// of the last direct call to <see cref="IAuthorizationEvaluator"/>.
/// </para>
/// </remarks>
sealed class DefaultOperationGrantAccessor : IOperationGrantAccessor {

	private readonly AsyncLocal<OperationState?> _operation = new();
	private OperationState _ambient = new();

	private OperationState State => this._operation.Value ?? this._ambient;

	public OperationGrant Current {
		get {
			var state = this.State;
			state.WasRead = true;
			return state.Grant ?? OperationGrant.Denied;
		}
	}

	public bool OwnerWasAutoStamped => this.State.OwnerWasAutoStamped;

	public bool WasRead => this.State.WasRead;

	public void Set(OperationGrant grant) {
		ArgumentNullException.ThrowIfNull(grant);
		this.State.Grant = grant;
	}

	public void MarkOwnerAutoStamped() {
		this.State.OwnerWasAutoStamped = true;
	}

	/// <summary>
	/// Starts fresh state for one operation. Call it from the async method that runs the operation:
	/// the caller's state returns when that method does.
	/// </summary>
	internal void BeginOperation() {
		var state = new OperationState();
		if (this._operation.Value is null) {
			this._ambient = state;
		}
		this._operation.Value = state;
	}

	private sealed class OperationState {
		public OperationGrant? Grant { get; set; }
		public bool OwnerWasAutoStamped { get; set; }
		public bool WasRead { get; set; }
	}

}
