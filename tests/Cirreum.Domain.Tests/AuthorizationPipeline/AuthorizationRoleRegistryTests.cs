namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Microsoft.Extensions.Logging.Abstractions;

public class AuthorizationRoleRegistryTests {

	/// <summary>A registry in which an agent also inherits the manager role, when told to.</summary>
	private sealed class Registry : AuthorizationRoleRegistryBase {
		public Registry(bool agentsAreManagers) : base(NullLogger.Instance) {
			this.DefaultInitializationAsync().GetAwaiter().GetResult();
			if (agentsAreManagers) {
				this._roleInheritance[ApplicationRoles.AppAgentRole].Add(ApplicationRoles.AppManagerRole);
			}
		}
	}

	[Fact]
	public void Registries_do_not_share_effective_roles() {
		var wide = new Registry(agentsAreManagers: true);
		var narrow = new Registry(agentsAreManagers: false);

		wide.GetEffectiveRoles([ApplicationRoles.AppAgentRole]).Should().Contain(ApplicationRoles.AppManagerRole);
		narrow.GetEffectiveRoles([ApplicationRoles.AppAgentRole]).Should().NotContain(ApplicationRoles.AppManagerRole);
	}

	/// <summary>An application's own registry that also knows <paramref name="custom"/>.</summary>
	private sealed class CustomRegistry : AuthorizationRoleRegistryBase {

		private readonly Role? _custom;

		public CustomRegistry(Role? custom) : base(NullLogger.Instance) {
			this._custom = custom;
			this.DefaultInitializationAsync().GetAwaiter().GetResult();
		}

		protected override void RegisterDynamicRoleDefinitions() {
			base.RegisterDynamicRoleDefinitions();
			if (this._custom is not null) {
				this._registeredRoles[this._custom] = this._custom;
			}
		}

	}

	[Fact]
	public void Registries_do_not_share_registered_roles() {
		var auditor = Role.ForNamespace("isolation", "auditor");

		var first = new CustomRegistry(auditor);
		var second = new CustomRegistry(null);

		first.GetRoleFromString(auditor).Should().Be(auditor);
		first.GetRegisteredRoles().Should().Contain(auditor);
		second.GetRoleFromString(auditor).Should().BeNull("another application in this process registered it");
		second.GetRegisteredRoles().Should().NotContain(auditor);
	}

	[Fact]
	public void Every_registry_knows_the_application_roles() {
		var registry = new CustomRegistry(null);

		registry.GetRegisteredRoles().Should().Contain(ApplicationRoles.GetRoles());
	}

}
