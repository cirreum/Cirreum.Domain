namespace Cirreum.Conductor.Intercepts;

using Cirreum.Caching;
using Cirreum.Caching.Configuration;
using Cirreum.Conductor;
using Cirreum.Conductor.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

sealed class QueryCaching<TOperation, TResultValue>
  : IIntercept<TOperation, TResultValue>
	where TOperation : ICacheableOperation<TResultValue> {

	private readonly ICacheService _cache;
	private readonly ConductorSettings _conductorSettings;
	private readonly CacheSettings _cacheSettings;
	private readonly CacheKeyContext _cacheKeyContext;
	private readonly ILogger<QueryCaching<TOperation, TResultValue>> _logger;

	public QueryCaching(
		[FromKeyedServices(CacheConsumers.QueryCaching)] ICacheService cache,
		ConductorSettings conductorSettings,
		CacheSettings cacheSettings,
		CacheKeyContext cacheKeyContext,
		ILogger<QueryCaching<TOperation, TResultValue>> logger) {

		this._cache = cache;
		this._conductorSettings = conductorSettings;
		this._cacheSettings = cacheSettings;
		this._cacheKeyContext = cacheKeyContext;
		this._logger = logger;
	}

	public async Task<Result<TResultValue>> HandleAsync(
		OperationContext<TOperation> context,
		OperationHandlerDelegate<TOperation, TResultValue> next,
		CancellationToken cancellationToken) {

		// The partition comes from the operation itself, never from state shared by the request, so
		// operations that run side by side cannot pick up each other's partition.
		string? partition = null;
		if (context.Operation is ICachePartitioned partitioned) {
			partition = partitioned.CachePartition;
			if (string.IsNullOrWhiteSpace(partition)) {
				// Only the handler can tell who the result belongs to, so it has to run every time.
				if (this._logger.IsEnabled(LogLevel.Debug)) {
					this._logger.LogDebug(
						"Not caching {QueryType}: the operation does not name its cache partition",
						context.OperationType);
				}
				return await next(context, cancellationToken);
			}
		}

		var cacheKey = this.ComposeCacheKey(context, partition);
		var cacheTags = this.ComposeCacheTags(context, partition);

		if (this._logger.IsEnabled(LogLevel.Information)) {
			this._logger.LogInformation(
				"Processing cacheable query: {QueryType} (CacheKey: {CacheKey})",
				context.OperationType,
				cacheKey);
		}

		var effectiveSettings = this.BuildEffectiveSettings(context.Operation, context.OperationType);

		// Get from Cache, or Read from real Handler and store in Cache.
		// Telemetry (hit/miss, duration) is handled by the InstrumentedCacheService decorator.
		var result = await this._cache.GetOrCreateAsync(
			cacheKey,
			async (ct) => await next(context, ct), // actual handler that reads data
			effectiveSettings,
			cacheTags,
			cancellationToken);

		if (this._logger.IsEnabled(LogLevel.Information)) {
			this._logger.LogInformation(
				"Query {QueryType} completed: Status={Status}",
				context.OperationType,
				result.IsSuccess ? "Success" : "Failed");
		}

		return result;
	}

	private CacheExpirationPolicy BuildEffectiveSettings(TOperation request, string queryTypeName) {
		var querySettings = request.CacheExpiration;
		var cacheOptions = this._conductorSettings.Cache;

		var expiration = querySettings.Expiration;
		var localExpiration = querySettings.LocalExpiration;
		var failureExpiration = querySettings.FailureExpiration;

		// Apply exact query-specific overrides (highest priority)
		if (cacheOptions.QueryOverrides.TryGetValue(queryTypeName, out var queryOverrides)) {
			expiration = queryOverrides.Expiration ?? expiration;
			localExpiration = queryOverrides.LocalExpiration ?? localExpiration;
			failureExpiration = queryOverrides.FailureExpiration ?? failureExpiration;

			if (this._logger.IsEnabled(LogLevel.Debug)) {
				this._logger.LogDebug("Applied exact override for {QueryType}", queryTypeName);
			}
		}

		// Apply global defaults from central CacheSettings for any remaining nulls
		var defaults = this._cacheSettings.DefaultExpiration;
		expiration ??= defaults.Expiration;
		localExpiration ??= defaults.LocalExpiration;
		failureExpiration ??= defaults.FailureExpiration;

		return new CacheExpirationPolicy(
			Expiration: expiration,
			LocalExpiration: localExpiration,
			FailureExpiration: failureExpiration
		);
	}

	private string ComposeCacheKey(OperationContext<TOperation> context, string? partition) {
		var key = partition is null
			? context.Operation.CacheKey
			: $"{partition}:boundary:{context.UserState.AuthenticationBoundary}:{context.Operation.CacheKey}";

		// Only an application sets this prefix; the framework does not.
		return this._cacheKeyContext.KeyPrefix is { } prefix
			? $"{prefix}:{key}"
			: key;
	}

	private string[]? ComposeCacheTags(OperationContext<TOperation> context, string? partition) {
		string[] tags = [
			.. partition is null ? (string[])[] : [partition],
			.. this._cacheKeyContext.ExtraTags ?? [],
			.. context.ExtraCacheTags,
			.. context.Operation.CacheTags ?? []
		];
		return tags.Length == 0 ? null : tags;
	}

}
