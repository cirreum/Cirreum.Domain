namespace Cirreum.Authorization.Diagnostics;

using Cirreum.Security;
using System.Text;

/// <summary>
/// The caller's identity as written to authorization log entries and denial messages.
/// </summary>
internal static class UserStateAuditExtensions {

	// Unicode LINE SEPARATOR and PARAGRAPH SEPARATOR break lines without being control characters.
	private const char LineSeparator = (char)0x2028;
	private const char ParagraphSeparator = (char)0x2029;

	extension(IUserState userState) {

		/// <summary>
		/// Gets <see cref="IUserState.Id"/> with control and line-separator characters removed.
		/// </summary>
		public string AuditId => Sanitize(userState.Id);

		/// <summary>
		/// Gets <see cref="IUserState.Name"/> with control and line-separator characters removed.
		/// </summary>
		public string AuditName => Sanitize(userState.Name);

		/// <summary>
		/// Gets the caller as <c>'name' (id)</c>.
		/// </summary>
		public string AuditLabel => $"'{userState.AuditName}' ({userState.AuditId})";

	}

	internal static string Sanitize(string? value) {
		if (string.IsNullOrEmpty(value)) {
			return string.Empty;
		}

		var firstUnsafe = -1;
		for (var i = 0; i < value.Length; i++) {
			if (IsUnsafe(value[i])) {
				firstUnsafe = i;
				break;
			}
		}
		if (firstUnsafe < 0) {
			return value;
		}

		var builder = new StringBuilder(value.Length);
		builder.Append(value, 0, firstUnsafe);
		for (var i = firstUnsafe + 1; i < value.Length; i++) {
			if (!IsUnsafe(value[i])) {
				builder.Append(value[i]);
			}
		}
		return builder.ToString();
	}

	private static bool IsUnsafe(char c) =>
		char.IsControl(c) || c is LineSeparator or ParagraphSeparator;

}
