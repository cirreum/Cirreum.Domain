namespace Cirreum.Domain.Tests.AuthorizationPipeline;

using Cirreum.Authorization;
using Cirreum.Authorization.Operations;
using Cirreum.Authorization.Operations.Grants;
using Cirreum.Conductor;
using Cirreum.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>The audit warns when a lookup that names no owner returns data and nothing checked the grant.</summary>
public class GrantedLookupAuditTests {

	public enum Outcome { FoundAndChecked, FoundUnchecked, FoundUncheckedAfterNestedCheck, NotFound }

	[RequiresGrant("read")]
	public sealed record AuditedQuery(Outcome Outcome) : IOwnerLookupOperation<string> {
		public string? OwnerId { get; set; }
	}

	public sealed class AuditedQueryHandler(IDispatcher dispatcher, IOperationGrantAccessor grants)
		: IOperationHandler<AuditedQuery, string> {

		public async Task<Result<string>> HandleAsync(AuditedQuery operation, CancellationToken cancellationToken) {
			if (operation.Outcome is Outcome.NotFound) {
				return Result<string>.Fail(new NotFoundException("widget"));
			}
			if (operation.Outcome is Outcome.FoundUncheckedAfterNestedCheck) {
				await dispatcher.DispatchAsync(new AuditedQuery(Outcome.FoundAndChecked), cancellationToken);
			}
			if (operation.Outcome is Outcome.FoundAndChecked) {
				_ = grants.Current;
			}
			return Result<string>.Success("widget");
		}

	}

	private sealed class CompanyOne<T> : IOperationGrantProvider {
		public ValueTask<OperationGrantResult> ResolveGrantsAsync<TAuthorizableObject>(
			AuthorizationContext<TAuthorizableObject> context,
			CancellationToken cancellationToken)
			where TAuthorizableObject : IAuthorizableObject => new(new OperationGrantResult(["company-1"]));
	}

	private sealed class EventIds : ILoggerProvider, ILogger {
		public List<int> Seen { get; } = [];
		public ILogger CreateLogger(string categoryName) => this;
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
		public bool IsEnabled(LogLevel logLevel) => true;
		public void Log<TState>(
			LogLevel logLevel, EventId eventId, TState state, Exception? exception,
			Func<TState, Exception?, string> formatter) => this.Seen.Add(eventId.Id);
		public void Dispose() { }
	}

	[Theory]
	[InlineData(Outcome.FoundAndChecked, false)]
	[InlineData(Outcome.FoundUnchecked, true)]
	[InlineData(Outcome.FoundUncheckedAfterNestedCheck, true)]
	[InlineData(Outcome.NotFound, false)]
	public async Task Warns_only_when_unchecked_data_is_returned(Outcome outcome, bool warns) {
		var log = new EventIds();
		using var provider = AuthorizationTestHost.Build(
			TestUserState.CreateAuthenticated("user-1", "User", [ApplicationRoles.AppUserRole]),
			services => {
				services.AddSingleton<ILoggerProvider>(log);
				services.AddOperationGrants<CompanyOne<GrantedLookupAuditTests>>();
			});
		using var scope = provider.CreateScope();

		await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(new AuditedQuery(outcome));

		log.Seen.Contains(9001).Should().Be(warns);
	}

}
