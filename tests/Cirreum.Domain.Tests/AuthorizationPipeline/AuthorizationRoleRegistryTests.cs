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

}
