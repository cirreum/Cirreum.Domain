# Backlog

Deferred work for **Cirreum.Domain**. Items here are tracked but not yet ready
to ship — either because the cost outweighs the benefit in isolation, or
because they're waiting on a forcing function (a related change, a consumer
upgrade, a coordinated multi-repo rollout).

## How this file works

- Each item is a `###` heading so it can be linked to and parsed.
- Each item declares **`SemVer:`** (`Patch` | `Minor` | `Major` | `Unspecified`),
  **`Trigger:`** (the human-readable condition that will make it ready), and
  **`Noted:`** (the date the item was added).
- The Cirreum DevOps release scripts (`PatchRelease`, `MinorRelease`,
  `MajorRelease`) surface items at-or-below the requested bump level so the
  operator can decide whether to fold them in before tagging.
- Items that ship: move from this file to `docs/CHANGELOG.md` under
  `[Unreleased]`. Items that grow into design discussions: promote to an ADR.

## Queued

### Move to Contracts 7.0

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

`Cirreum.Contracts` 7.0.0-preview.1 changes two things that Domain must take up:

- **`CacheKeyContext` is removed.** The framework stopped setting it in 5.2.2. Also remove its registration
  in `CacheServiceCollectionExtensions`, the unread parameter of `OperationGrantEvaluator`, and its use in
  `QueryCaching`, which is there only for applications that set it themselves.
- **`OperationContext<T>.ParentOperationId` is new** and is `null` until `OperationContextFactory` supplies
  it. It is the id of the operation that dispatched this one. Keep the current operation in an
  `AsyncLocal`, restore it when a nested dispatch ends, and test nested operations that run in parallel.
  Do not read it from `Activity.Current`: the parent span may be missing when the trace is not sampled.

### Remove inert telemetry members

- **SemVer:** Major
- **Trigger:** the next Domain major taken for another reason.
- **Noted:** 2026-10-25

All are public and none is used:

- `CacheTelemetry.CallerTag` and the `caller` parameter of `CacheTelemetry.RecordOperation` — not
  recorded since 5.1.0.
- `ConductorTelemetry.OperationSucceededTag` — not recorded since 5.1.0.
- `RemoteClient.ActivitySource` and the `activitySource` constructor parameter — stored and never
  read; spans come from the shared `RemoteServicesClient` source.

Delete outright and list each in that major's migration doc.

### Grantable operations on a host that does not run the grant gate

- **SemVer:** Minor
- **Trigger:** an application dispatches a granted operation in-process on a client, or the
  boot-time check is next changed.
- **Noted:** 2026-11-29

`DefaultAuthorizationEvaluator` runs the grant gate (Stage 1, Step 0) only when an
`OperationGrantEvaluator` is registered. A host that registers none — a client runtime, typically —
skips it, so a grants-only operation (a grant interface, no `IAuthorizer<T>`) has no source of
authorization there. With no constraint or policy in the application it is denied on every dispatch
as "has no authorizers or applicable policies".

`AuthorizationStartupValidator.FindUnauthorizableOperations` does not see this: `IsGrantable`
counts any grantable operation as alive by its type alone, whether or not the grant gate exists on
the host.

Latent today — these operations are sent to the server that enforces them, not dispatched locally.
Decide whether the boot-time check should take the grant gate's presence into account, and what a
host without one should be told about its grants-only operations, before changing it: failing the
boot of a client that never dispatches them would be worse than the gap.

### An operation can run with no authorization check that applies to it

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

An authorizable operation with no `IAuthorizer<T>` is denied only when the application has no constraint
and no policy at all. One policy that does not apply to the operation is enough for it to run. Confirmed
2026-12-19 with a test. Deny when nothing that applies to the operation ran. Major because operations that
run today would be denied.

### Grants are not enforced when no grant provider is registered

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

Without `AddOperationGrants`, a server runs granted operations with no owner check: a caller wrote to
another company in a test on 2026-12-19. Deny them, or fail at startup. Decide it together with
"Grantable operations on a host that does not run the grant gate".

### An `IAuthorizer<T>` that does not derive from `AuthorizerBase<T>` is ignored

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

It is registered but never run. Confirmed 2026-12-19 with a test. Run it, or fail at startup. At the same
time, register every matching interface of a class that implements several `IAuthorizer<T>` or
`IValidator<T>`: only the first is registered, here and in `AuthorizationStartupValidator`.

### `RemoteClient` throws a timeout as a cancellation

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

An `HttpClient` timeout is thrown as `TaskCanceledException`, so a caller cannot tell it from its own
cancellation, and it is the one network failure that is not returned as a failed result. Return it when the
caller's token is not cancelled. Major because applications may catch the exception. Decide at the same time
whether `IsTransient` should retry a 429 or 503: today no `ApiException` is retried.

### Keep registered roles per host, not per process

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

`AuthorizationRoleRegistryBase._registeredRoles` is static, so hosts in one process, mostly test hosts, see
each other's roles. Its cache of effective roles became an instance field in 5.2.2. This field is
`protected internal`, so changing it breaks a derived class that uses it. No Cirreum package does.

### A direct authorization check inside a handler replaces its grant

- **SemVer:** Major
- **Trigger:** the Domain .NET 11 branch.
- **Noted:** 2026-12-19

Since 5.2.2 each dispatched operation has its own grant. A handler that calls `IAuthorizationEvaluator`
itself, for another operation, still replaces its own. Decide whether a direct check should have a grant
of its own, and how its caller would then read it.
