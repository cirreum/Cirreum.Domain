namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// A self-scoped operation is the caller's own only when its id equals the caller's id
/// exactly. The application's lookup that follows is exact, so a looser match here would
/// admit a request for a different record.
/// </summary>
public class SelfScopedIdentityMatchTests {

	private const string CallerId = "User-Abc";

	private static async Task<Result<string>> DispatchAsync(string? requestedId) {
		var user = TestUserState.CreateAuthenticated(CallerId, "Pat Example", [ApplicationRoles.AppUserRole]);
		using var provider = AuthorizationTestHost.Build(user);
		return await provider.GetRequiredService<IDispatcher>()
			.DispatchAsync(new ReadOwnProfileQuery { Id = requestedId });
	}

	[Fact]
	public async Task Id_equal_to_the_caller_id_is_allowed() {
		var result = await DispatchAsync(CallerId);

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		result.Value.Should().Be(CallerId);
	}

	[Fact]
	public async Task Missing_id_is_filled_with_the_caller_id() {
		var result = await DispatchAsync(null);

		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		result.Value.Should().Be(CallerId);
	}

	[Theory]
	[InlineData("user-abc")]
	[InlineData("USER-ABC")]
	public async Task Id_differing_only_by_case_is_denied(string requestedId) {
		var result = await DispatchAsync(requestedId);

		result.IsSuccess.Should().BeFalse();
		result.Error.Should().BeOfType<ForbiddenAccessException>()
			.Which.Message.Should().Contain("not the resource owner");
	}

	[Fact]
	public async Task Id_of_another_user_is_denied() {
		var result = await DispatchAsync("someone-else");

		result.IsSuccess.Should().BeFalse();
		result.Error.Should().BeOfType<ForbiddenAccessException>();
	}

}
