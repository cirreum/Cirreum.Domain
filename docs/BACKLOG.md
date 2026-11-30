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
