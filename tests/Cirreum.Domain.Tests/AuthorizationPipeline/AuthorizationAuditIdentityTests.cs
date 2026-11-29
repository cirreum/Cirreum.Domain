namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Diagnostics;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// Authorization log entries and denial messages identify the caller by id as well as
/// by display name, and neither value can break a log line.
/// </summary>
public class AuthorizationAuditIdentityTests {

	[Fact]
	public async Task Allowed_entry_carries_the_user_id_and_the_display_name() {

		var user = TestUserState.CreateAuthenticated(
			TestGrantProvider.GrantedUserId, "Pat Example", [ApplicationRoles.AppUserRole]);
		var logs = new CapturingLoggerProvider();
		using var provider = AuthorizationTestHost.Build(user, s => s.AddLogging(b => b.AddProvider(logs)));

		var result = await provider.GetRequiredService<IDispatcher>().DispatchAsync(new WriteWidgetCommand());

		result.IsSuccess.Should().BeTrue();
		var entry = logs.Entries.Single(e => e.Message.Contains("was ALLOWED access"));
		entry.Properties["UserId"].Should().Be(TestGrantProvider.GrantedUserId);
		entry.Properties["UserName"].Should().Be("Pat Example");
		entry.Message.Should().StartWith($"User 'Pat Example' ({TestGrantProvider.GrantedUserId}) was ALLOWED access");
	}

	[Fact]
	public async Task Two_users_with_the_same_display_name_are_distinguishable() {

		var messages = new List<string>();
		foreach (var id in new[] { TestGrantProvider.GrantedUserId, "another-user" }) {
			var user = TestUserState.CreateAuthenticated(id, "Pat Example", []);
			var logs = new CapturingLoggerProvider();
			using var provider = AuthorizationTestHost.Build(user, s => s.AddLogging(b => b.AddProvider(logs)));

			await provider.GetRequiredService<IDispatcher>().DispatchAsync(new WriteWidgetCommand());

			messages.Add(logs.Entries.Single(e => e.Message.Contains("was DENIED access")).Message);
		}

		messages[0].Should().NotBe(messages[1]);
	}

	[Fact]
	public async Task Denial_message_names_the_user_by_display_name_and_id() {

		var user = TestUserState.CreateAuthenticated("user-42", "Pat Example", []);
		using var provider = AuthorizationTestHost.Build(user);

		var result = await provider.GetRequiredService<IDispatcher>().DispatchAsync(new WriteWidgetCommand());

		result.Error.Should().BeOfType<ForbiddenAccessException>()
			.Which.Message.Should().Be("User 'Pat Example' (user-42) has no assigned roles.");
	}

	[Fact]
	public async Task Line_breaks_in_a_display_name_do_not_reach_the_log_entry() {

		var forged = "Pat\r\nUser 'Admin' (admin) was ALLOWED access to 'Everything'.";
		var user = TestUserState.CreateAuthenticated("user-42", forged, []);
		var logs = new CapturingLoggerProvider();
		using var provider = AuthorizationTestHost.Build(user, s => s.AddLogging(b => b.AddProvider(logs)));

		var result = await provider.GetRequiredService<IDispatcher>().DispatchAsync(new WriteWidgetCommand());

		var entry = logs.Entries.Single(e => e.Level == LogLevel.Warning && e.Message.Contains("was DENIED access"));
		((string)entry.Properties["UserName"]!).Should().NotContainAny("\r", "\n");
		entry.Message.Split('\n')[0].Should().Contain("(user-42) was DENIED access");
		result.Error!.Message.Should().NotContainAny("\r", "\n");
	}

	[Theory]
	[InlineData(null, "")]
	[InlineData("", "")]
	[InlineData("Pat Example", "Pat Example")]
	[InlineData("Pat\r\nExample", "PatExample")]
	[InlineData("\tPat\0 Example", "Pat Example")]
	[InlineData("Zoë Åström 山田", "Zoë Åström 山田")]
	public void Sanitize_removes_control_and_line_separator_characters_only(string? value, string expected) {
		UserStateAuditExtensions.Sanitize(value).Should().Be(expected);
	}

	[Fact]
	public void Sanitize_removes_escape_and_unicode_line_separators() {
		var value = "Pat" + (char)0x1B + "[31m" + (char)0x2028 + "Exa" + (char)0x2029 + "mple";
		UserStateAuditExtensions.Sanitize(value).Should().Be("Pat[31mExample");
	}

}
