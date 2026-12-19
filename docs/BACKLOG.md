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

### `RemoteClient` reports status 500 when the error body has no status

- **SemVer:** Patch
- **Trigger:** the next Domain release. Fix on .NET 10 and carry to the .NET 11 branch.
- **Noted:** 2026-12-19

`ApiException.Model.StatusCode` comes only from the response body. A body that is empty, is not JSON,
or has no `status` leaves the model's default of 500, so a 404, 429 or 503 from a proxy, a gateway or
another company's API reads as a server error. Confirmed 2026-12-19 with a test for each.

In `ParseErrorResponse`, set the model's status from `response.StatusCode` when the body does not give
one, including in the default model. A problem document sent with a 200 keeps the status in its body.

Decide separately whether `IsTransient` should retry a 429 or 503: today no `ApiException` is retried.

### Correlation ids are random when the trace is not sampled

- **SemVer:** Patch
- **Trigger:** the next Domain release. Fix on .NET 10 and carry to the .NET 11 branch.
- **Noted:** 2026-12-18

`OperationContextFactory` takes `OperationId` and `CorrelationId` from the operation's own span. When
the request's trace is not sampled that span is not created, and each operation falls back to its own
random `CorrelationId`: nested operations in one request cannot be linked, and the id matches nothing
in the request's logs. The server and console hosts sample 20% of traces outside development, so
this is most production requests. The missing spans were confirmed 2026-12-18 in a scratch ASP.NET
Core app with the sampler set to 0.

The request's activity is still current, so fall back to `Activity.Current?.TraceId` before a random
id. Test with a parent activity and no listener on Conductor's source: two nested operations share
the parent's trace id and have different operation ids.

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
