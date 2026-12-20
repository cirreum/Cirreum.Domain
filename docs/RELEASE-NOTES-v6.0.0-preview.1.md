# Cirreum.Domain 6.0.0-preview.1 — Domain on .NET 11

The first preview of Cirreum.Domain 6.0.0, the package's move to .NET 11. It also makes authorization
stricter: an operation that nobody protected no longer runs.

## What's in this preview

**Targets `net11.0`.** `net10.0` applications stay on 5.x, which continues to be serviced.

**Every operation needs its own check.** That is an authorizer, a grant interface or a policy attribute. A
single application-wide policy used to be enough to let an operation without any of them run. An
owner-scoped operation is also refused when no grant provider is registered, and so is one whose authorizer
cannot run.

**Mistakes show at startup.** An application does not start when it handles an operation that would always
be refused. The message names each one.

**Self-scoped operations work without a grant provider.** Callers reach their own record and no other.

**A handler keeps its own grant and caller** when it checks something else through
`IAuthorizationEvaluator`.

**Timeouts are ordinary failures.** `RemoteClient` returns them in the result, with a `TimeoutException`.

**Nested operations name their caller.** `OperationContext<T>.ParentOperationId` is filled in, also when no
trace is recorded.

**On `Cirreum.Contracts` 7.0.0-preview.2 and `Cirreum.Kernel` 3.0.0-preview.2.** Everything in 5.2.2 is
included.

## Compatibility

Breaking: see [MIGRATION-v6.md](MIGRATION-v6.md). Start the application after upgrading, because the
authorization rules show up there and not in the build. This is a prerelease; the 6.0.0 surface may still
change before GA.

## See also

- [MIGRATION-v6.md](MIGRATION-v6.md)
- [CHANGELOG.md](CHANGELOG.md) — `[Unreleased]` collects every 6.0.0 change across the previews.
