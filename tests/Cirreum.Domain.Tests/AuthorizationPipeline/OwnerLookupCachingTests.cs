namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Caching;
using Cirreum.Conductor;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Cached owner lookups, dispatched through the production pipeline with a real cache.</summary>
public class OwnerLookupCachingTests {

	[RequiresGrant("read")]
	public sealed record ReportQuery : IOwnerCacheableLookupOperation<string> {
		public string? OwnerId { get; set; }
		public string CacheKey => "report";
		public CacheExpirationPolicy CacheExpiration => new(Expiration: TimeSpan.FromMinutes(5));
	}

	/// <summary>Counts handler runs.</summary>
	public sealed class ReportStore {
		private int _runs;
		public int Runs => this._runs;
		public string Load(string? owner) {
			var run = Interlocked.Increment(ref this._runs);
			return $"report of {owner ?? "whoever asked"}, run {run}";
		}
	}

	public sealed class ReportQueryHandler(ReportStore store) : IOperationHandler<ReportQuery, string> {
		public Task<Result<string>> HandleAsync(ReportQuery operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success(store.Load(operation.OwnerId)));
	}

	/// <summary>Grants every caller both companies.</summary>
	private sealed class BothCompanies<T> : IOperationGrantProvider {
		public ValueTask<OperationGrantResult> ResolveGrantsAsync<TAuthorizableObject>(
			AuthorizationContext<TAuthorizableObject> context,
			CancellationToken cancellationToken)
			where TAuthorizableObject : IAuthorizableObject =>
			new(new OperationGrantResult(["company-1", "company-2"]));
	}

	/// <summary>Holds each lookup, once authorized, until both have been.</summary>
	private sealed class WaitForBoth : IIntercept<ReportQuery, string> {

		private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _arrived;

		public async Task<Result<string>> HandleAsync(
			OperationContext<ReportQuery> context,
			OperationHandlerDelegate<ReportQuery, string> next,
			CancellationToken cancellationToken) {
			if (Interlocked.Increment(ref this._arrived) == 2) {
				this._both.SetResult();
			}
			await this._both.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
			return await next(context, cancellationToken);
		}

	}

	private static ServiceProvider Build(ReportStore store, bool parallel = false) {
		var user = TestUserState.CreateAuthenticated("user-1", "User", [ApplicationRoles.AppUserRole]);
		return AuthorizationTestHost.Build(
			user,
			services => {
				services.AddSingleton(store);
				services.AddInMemoryCacheService();
				services.AddOperationGrants<BothCompanies<OwnerLookupCachingTests>>();
			},
			options => {
				if (parallel) {
					// Custom intercepts run after authorization and before caching.
					var wait = new WaitForBoth();
					options.AddCustomIntercepts(builder => builder.Intercepts.Add(
						ServiceDescriptor.Singleton<IIntercept<ReportQuery, string>>(wait)));
				}
			});
	}

	private static async Task<string> ReadAsync(IServiceProvider services, string? owner) {
		var result = await services.GetRequiredService<IDispatcher>().DispatchAsync(new ReportQuery { OwnerId = owner });
		result.IsSuccess.Should().BeTrue("dispatch failed with: {0}", result.Error?.ToString() ?? "<no error>");
		return result.Value!;
	}

	[Fact]
	public async Task Same_owner_is_served_from_the_cache() {
		var store = new ReportStore();
		using var provider = Build(store);
		using var scope = provider.CreateScope();

		var first = await ReadAsync(scope.ServiceProvider, "company-1");
		var second = await ReadAsync(scope.ServiceProvider, "company-1");

		second.Should().Be(first);
		store.Runs.Should().Be(1);
	}

	[Fact]
	public async Task Owners_do_not_share_an_entry() {
		using var provider = Build(new ReportStore());
		using var scope = provider.CreateScope();

		(await ReadAsync(scope.ServiceProvider, "company-1")).Should().StartWith("report of company-1");
		(await ReadAsync(scope.ServiceProvider, "company-2")).Should().StartWith("report of company-2");
	}

	[Fact]
	public async Task Lookup_that_names_no_owner_runs_its_handler_every_time() {
		// Only the handler checks ownership here, so a cache hit would skip the check.
		var store = new ReportStore();
		using var provider = Build(store);
		using var scope = provider.CreateScope();

		await ReadAsync(scope.ServiceProvider, null);
		await ReadAsync(scope.ServiceProvider, null);

		store.Runs.Should().Be(2);
	}

	[Fact]
	public async Task Parallel_lookups_in_one_request_keep_their_own_owner() {
		using var provider = Build(new ReportStore(), parallel: true);
		using var scope = provider.CreateScope();

		var reports = await Task.WhenAll(
			ReadAsync(scope.ServiceProvider, "company-1"),
			ReadAsync(scope.ServiceProvider, "company-2"));
		reports[0].Should().StartWith("report of company-1");
		reports[1].Should().StartWith("report of company-2");

		(await ReadAsync(scope.ServiceProvider, "company-1")).Should().Be(reports[0]);
		(await ReadAsync(scope.ServiceProvider, "company-2")).Should().Be(reports[1]);
	}

	[Fact]
	public async Task Owner_tag_removes_only_that_owners_entry() {
		var store = new ReportStore();
		using var provider = Build(store);
		using var scope = provider.CreateScope();
		await ReadAsync(scope.ServiceProvider, "company-1");
		await ReadAsync(scope.ServiceProvider, "company-2");

		await provider.GetRequiredService<ICacheService>().RemoveByTagAsync("owner:company-1");

		await ReadAsync(scope.ServiceProvider, "company-2");
		store.Runs.Should().Be(2);
		await ReadAsync(scope.ServiceProvider, "company-1");
		store.Runs.Should().Be(3);
	}

}
