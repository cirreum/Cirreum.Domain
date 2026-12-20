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

### Retry a 429 or 503 in `RemoteClient`

- **SemVer:** Minor
- **Trigger:** an application starts to use `WithRetryAsync`. None does today.
- **Noted:** 2026-12-19

`IsTransient` covers `HttpRequestException` and `TimeoutException`. A 429 or 503 arrives as an
`ApiException`, which is never retried, although the server asks for exactly that. Honour `Retry-After`
when the response has one.
