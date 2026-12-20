namespace Cirreum.Authorization.Operations;

/// <summary>
/// Keeps one <typeparamref name="TState"/> per operation within a request, so that operations which are
/// nested, or run side by side, do not replace each other's.
/// </summary>
/// <remarks>
/// Both <c>Begin</c> methods must be called directly from the async method that the state is for: the
/// previous state comes back when that method returns.
/// </remarks>
sealed class OperationLocal<TState> where TState : class, new() {

	private readonly AsyncLocal<Entry?> _operation = new();

	// What code outside an operation sees: the outermost operation's state, also after it has ended.
	private Entry _ambient = new();

	public TState Current => (this._operation.Value ?? this._ambient).State;

	/// <summary>Starts an operation with a state of its own.</summary>
	public void BeginOperation() {
		var entry = new Entry();
		if (this._operation.Value is null) {
			this._ambient = entry;
		}
		this._operation.Value = entry;
	}

	/// <summary>
	/// Starts an authorization check. The first one in an operation is the operation's own. Any other is
	/// made by its handler, and gets a separate state.
	/// </summary>
	public void BeginCheck() {
		if (this._operation.Value is not { } entry) {
			return;
		}
		if (entry.IsChecked) {
			entry = new Entry();
			this._operation.Value = entry;
		}
		entry.IsChecked = true;
	}

	private sealed class Entry {
		public TState State { get; } = new();
		public bool IsChecked { get; set; }
	}

}
