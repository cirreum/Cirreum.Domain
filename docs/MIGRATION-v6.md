# Cirreum.Domain v5 → v6 Migration

## Why v6

v6 is Domain's move to .NET 11. It also closes several ways in which an operation could run without the
authorization its author expected.

The rule is now: **an operation runs only when a check written for that operation ran and passed.**

## Breaking Changes — Find/Replace Table

| v5 | v6 |
|---|---|
| `net10.0` | `net11.0`. A `net10.0` application stays on Domain 5.x. |
| An operation covered only by a constraint or an application-wide policy | Give it an authorizer, a grant interface or a policy attribute. See below. |
| An `IOwner…Operation` in an application with no grant provider | Register one with `AddOperationGrants<TProvider>()`. Server and console hosts find it by themselves. |
| `class MyAuthorizer : IAuthorizer<T>` | `class MyAuthorizer : AuthorizerBase<T>` |
| Two authorizers for one type | One authorizer. Combine their rules, or use `Include`. |
| Reading `IOperationGrantAccessor` after calling `IAuthorizationEvaluator` in a handler | Use the result of the call, and the owner it filled in on the object. |
| `new OperationGrantEvaluator(factory, accessor, cacheKeyContext)` | `new OperationGrantEvaluator(accessor, factory)` |
| `: RemoteClient(client, logger, environment, activitySource)` | `: RemoteClient(client, logger, environment)`. Drop the parameter from your own constructor too. |
| `catch (TaskCanceledException)` around a `RemoteClient` call, for timeouts | `result.Error is TimeoutException` |
| `error is TaskCanceledException { InnerException: TimeoutException }` | `error is TimeoutException` |
| `CacheTelemetry.RecordOperation(key, isHit, …)` | `CacheTelemetry.RecordOperation(isHit, …)` |
| `CacheTelemetry.CallerTag`, `ConductorTelemetry.OperationSucceededTag` | Nothing; they were not recorded. `operation.status` tells whether an operation succeeded. |
| `CacheKeyContext` | See `Cirreum.Contracts`' v7 migration guide. |

## Giving an operation its own check

An authorizer:

```csharp
public sealed class ArchiveReportAuthorizer : AuthorizerBase<ArchiveReport> {
	public ArchiveReportAuthorizer() {
		this.HasRole(AppRoles.Manager);
	}
}
```

A grant interface, when access depends on who owns the data:

```csharp
[RequiresGrant("archive")]
public sealed record ArchiveReport : IOwnerMutateOperation {
	public string? OwnerId { get; set; }
}
```

A policy attribute, when the same rule protects several operations:

```csharp
[BusinessHoursOnly]
public sealed record ArchiveReport : IAuthorizableOperation;

public sealed class BusinessHoursPolicy : AttributePolicyAuthorizerBase<BusinessHoursOnlyAttribute> {
	// ...
}
```

The attribute counts only when its policy supports the host and applies to the call. If it can stop
applying, for example outside certain hours, give the operation an authorizer as well.

Constraints and application-wide policies work as before: they can refuse any operation.

## Migration Walkthrough

1. **Target `net11.0`** and take `Cirreum.Contracts` 7.0 and `Cirreum.Kernel` 3.0 with it.
2. **Build, and start the application.** If something has no check of its own, it does not start, and the message
   names every operation and authorizer to fix.
3. **Fix each one** as shown above. Do not add an authorizer that allows everybody only to get it
   started: the operation was unprotected until now.
4. **Check classes that validate several types.** Every `IValidator<T>` they implement now runs, so a request
   that used to pass may be found invalid.
5. **Check handlers that call `IAuthorizationEvaluator`.** They now keep their own grant and caller.
6. **Check code that shows a message for a timeout.** It now arrives in the result. Catching
   `OperationCanceledException` is needed only where you cancel requests yourself, and around the `Raw`
   methods, which have not changed.
7. **Check what you pass to `WithRetryAsync`.** A timeout is now tried again, and the server may already have
   carried out the first request. Use it only for requests that are safe to repeat.

## What Didn't Change

- The spans and metrics of `RemoteClient`, apart from timeouts being counted as failures.
- Operations with one authorizer, and owner-scoped operations with a grant provider.
- A client may still share the server's domain. Only the operations it handles itself are checked when it
  starts.
- Deny codes. A missing check uses `NO_AUTHORIZERS_REGISTERED`.

## Downstream Package Impact

Every package that references Domain moves to `net11.0` with its own major.
