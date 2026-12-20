namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization.Operations.Grants.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

public class GrantCacheSettingsTests {

	private static IConfiguration VersionSeven { get; } = new ConfigurationBuilder()
		.AddInMemoryCollection(new Dictionary<string, string?> {
			[$"{OperationGrantCacheSettings.SectionPath}:Version"] = "7"
		})
		.Build();

	private static int RegisteredVersion(IServiceCollection services) {
		var descriptor = services.Single(sd => sd.ServiceType == typeof(OperationGrantCacheSettings));
		return ((OperationGrantCacheSettings)descriptor.ImplementationInstance!).Version;
	}

	[Fact]
	public void Configuration_applies_after_AddOperationGrants() {
		// An application registers its provider; the host then adds grants with its configuration.
		var services = new ServiceCollection();
		services.AddOperationGrants<RevocableGrantProvider<GrantCacheSettingsTests>>();

		services.AddGrantAuthorization(VersionSeven, assemblies: []);

		RegisteredVersion(services).Should().Be(7);
	}

	[Fact]
	public void First_configuration_wins() {
		var services = new ServiceCollection();
		services.AddGrantAuthorization(assemblies: [], configureCaching: settings => settings.Version = 3);

		services.AddGrantAuthorization(VersionSeven, assemblies: []);

		RegisteredVersion(services).Should().Be(3);
	}

	[Fact]
	public void Settings_the_application_registered_itself_are_kept() {
		var services = new ServiceCollection();
		services.AddSingleton(new OperationGrantCacheSettings { Version = 5 });

		services.AddGrantAuthorization(VersionSeven, assemblies: []);

		RegisteredVersion(services).Should().Be(5);
	}

}
