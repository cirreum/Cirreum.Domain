namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Resources;
using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Root defaults let every user read. A folder that does not inherit shuts them out, for itself and for
/// what it holds, in whichever order things are checked and however ancestors are loaded.
/// </summary>
public class ResourceAccessInheritanceTests {

	private static readonly Permission Read = new("tests", "read");

	private static AccessEntry UsersMayRead => new() { Role = ApplicationRoles.AppUserRole, Permissions = [Read] };

	public sealed record Folder(
		string? ResourceId,
		string? ParentResourceId = null,
		bool InheritPermissions = true) : IProtectedResource {

		public IReadOnlyList<AccessEntry> AccessList { get; init; } = [];
		public IReadOnlyList<string> AncestorResourceIds { get; init; } = [];
		public static IReadOnlyList<AccessEntry> RootDefaults => [UsersMayRead];

	}

	private sealed class Folders(Dictionary<string, Folder> all) : IAccessEntryProvider<Folder> {
		public ValueTask<Folder?> GetByIdAsync(string resourceId, CancellationToken cancellationToken) =>
			new(all.GetValueOrDefault(resourceId));
	}

	/// <summary>Checks the folders in the given order, in one request, and returns the ones allowed.</summary>
	private static async Task<string[]> AllowedAsync(bool batch, string order, params Folder[] folders) {
		var all = folders.ToDictionary(f => f.ResourceId!);
		if (batch) {
			foreach (var folder in folders) {
				var ancestors = new List<string>();
				for (var id = folder.ParentResourceId; id is not null; id = all[id].ParentResourceId) {
					ancestors.Add(id);
				}
				all[folder.ResourceId!] = folder with { AncestorResourceIds = ancestors };
			}
		}

		using var provider = AuthorizationTestHost.Build(
			TestUserState.CreateAuthenticated("user-1", "User", [ApplicationRoles.AppUserRole]),
			services => {
				services.AddScoped<IAccessEntryProvider<Folder>>(_ => new Folders(all));
				services.AddResourceAccess(_ => { });
			});
		using var scope = provider.CreateScope();

		// The evaluator reads the caller from the authorization pipeline, so one operation runs first.
		await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(new ReadOwnProfileQuery());
		var evaluator = scope.ServiceProvider.GetRequiredService<IResourceAccessEvaluator>();

		var allowed = new List<string>();
		foreach (var id in order.Split(' ')) {
			if ((await evaluator.CheckAsync(all[id], Read)).IsSuccess) {
				allowed.Add(id);
			}
		}
		return [.. allowed.Order()];
	}

	public static TheoryData<bool, string> Orders => new() {
		{ false, "root private child grandchild" },
		{ false, "grandchild child private root" },
		{ false, "private grandchild child root" },
		{ true, "root private child grandchild" },
		{ true, "grandchild child private root" },
		{ true, "private grandchild child root" }
	};

	[Theory]
	[MemberData(nameof(Orders))]
	public async Task Folder_that_does_not_inherit_shuts_out_root_defaults_for_what_it_holds(bool batch, string order) {
		var allowed = await AllowedAsync(batch, order,
			new Folder("root"),
			new Folder("private", "root", InheritPermissions: false),
			new Folder("child", "private"),
			new Folder("grandchild", "child"));

		allowed.Should().Equal("root");
	}

	[Theory]
	[MemberData(nameof(Orders))]
	public async Task Folder_that_does_not_inherit_passes_on_its_own_entries(bool batch, string order) {
		var allowed = await AllowedAsync(batch, order,
			new Folder("root"),
			new Folder("private", "root", InheritPermissions: false) { AccessList = [UsersMayRead] },
			new Folder("child", "private"),
			new Folder("grandchild", "child"));

		allowed.Should().Equal("child", "grandchild", "private", "root");
	}

	[Theory]
	[MemberData(nameof(Orders))]
	public async Task Root_defaults_reach_everything_that_inherits(bool batch, string order) {
		var allowed = await AllowedAsync(batch, order,
			new Folder("root"),
			new Folder("private", "root"),
			new Folder("child", "private"),
			new Folder("grandchild", "child"));

		allowed.Should().Equal("child", "grandchild", "private", "root");
	}

	[Theory]
	[MemberData(nameof(Orders))]
	public async Task Root_defaults_apply_below_a_root_that_does_not_inherit(bool batch, string order) {
		var allowed = await AllowedAsync(batch, order,
			new Folder("root", InheritPermissions: false),
			new Folder("private", "root"),
			new Folder("child", "private"),
			new Folder("grandchild", "child"));

		allowed.Should().Equal("child", "grandchild", "private", "root");
	}

}
