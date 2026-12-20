# Cirreum.Domain Changelog

All notable changes to **Cirreum.Domain** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

### Security

- **An operation with no check of its own is refused.** One constraint or policy anywhere in the application
  was enough to let it run, even a policy that did not apply to it. An operation now needs its own
  authorizer, a grant interface, or an attribute handled by an `AttributePolicyAuthorizerBase<TAttribute>`.
  The same goes for an object passed to `IAuthorizationEvaluator`.
- **An owner-scoped operation is refused when no grant provider is registered.** It could run without any
  check of the owner.
- **An `IAuthorizer<T>` that does not derive from `AuthorizerBase<T>` refuses its operation.** It was
  registered and never run.
- **A check that a handler makes itself no longer replaces the handler's grant or caller.** After a call to
  `IAuthorizationEvaluator`, `IOperationGrantAccessor` and `IAuthorizationContextAccessor` described that
  call. When it was made for another user, the handler's resource checks ran as that user.

### Added

- Self-scoped operations work without a grant provider: a caller reaches their own record and no other.
- `OperationContext<T>.ParentOperationId` holds the id of the operation that dispatched this one, also when
  no trace is recorded.

### Changed

- **Breaking:** targets `net11.0`, on `Cirreum.Contracts` 7.0 and `Cirreum.Kernel` 3.0.
- **Breaking:** an application does not start when it handles an operation that the rules
  above always refuse, or has an authorizer that cannot run. The message names each one. Before, a single
  constraint or policy turned this check off. Operations that an application only sends are not checked.
- **Breaking:** `OperationGrantEvaluator`'s constructor takes the accessor first and an optional
  `IOperationGrantFactory`, and no `CacheKeyContext`.
- **Breaking:** `RemoteClient` returns a request timeout as a failed result with a `TimeoutException`,
  instead of throwing `TaskCanceledException`. It is counted as a failed request, not a canceled one, and
  `WithRetryAsync` tries it again. Cancellation by the caller is still thrown.
- **Breaking:** each role registry keeps its own registered roles. Applications in one process, such as test
  hosts, saw each other's. `AuthorizationRoleRegistryBase._registeredRoles` is now an instance field, and
  `protected` instead of `protected internal`.
- A class that implements `IValidator<T>` for several types is registered for all of them, not only the
  first.

### Removed

- The registration of `CacheKeyContext`, which `Cirreum.Contracts` 7.0 removes.
- `RemoteClient.ActivitySource` and the `activitySource` constructor parameter. It was never used: spans
  come from the `Cirreum.RemoteServices.Client` source, as before.
- `CacheTelemetry.CallerTag`, the `caller` parameter of `CacheTelemetry.RecordOperation`, and
  `ConductorTelemetry.OperationSucceededTag`. None has been recorded since 5.1.0.

## [5.2.2] - 2026-12-19

### Security

- **A cached owner lookup could return another owner's data.** The cache key took its owner from an
  object shared by the whole request, so two lookups running side by side could use each other's owner,
  and lookups that named no owner shared one entry between all tenants. The owner now comes from the
  operation itself, and a lookup that names no owner is not cached. Affects `IOwnerCacheableLookupOperation<T>`
  in an application that registers a cache service.
- **A nested operation replaced the grant of the one that dispatched it.** A handler that dispatched
  another operation and then read `IOperationGrantAccessor.Current` saw the other operation's grant, which
  may cover more owners. `OwnerWasAutoStamped` had the same problem. Each dispatched operation now has its
  own grant, including operations that run in parallel.
- **A folder that does not inherit still passed root defaults to what it holds.** With
  `InheritPermissions = false`, the folder itself shut root defaults out but its children received them.
  Checking a child first could open the folder too, for the rest of the request. Root defaults now stop
  at that folder unless it is itself at the root.
- **One user's directory groups appeared in other users' profiles.** `ClaimsUserProfileEnricher` added
  groups to a list that every profile in the process shared. Affects tokens that carry `groups` claims.

### Fixed

- A class that handles several operations, or several domain events, is registered for all of them.
  Only the first was registered: the others failed as having no handler, or the event was lost silently.
- Fire-and-forget event handlers run in a service scope of their own, which lasts until they finish.
  They used the caller's, which could be disposed while they ran. On a client, which has one scope
  for its lifetime, they still use that one.
- An operation with several validators reports each failure once.
- Dispatching an operation as a base result type no longer breaks later dispatches of it.
- With no intercepts registered, an exception from an asynchronous handler is returned as a failed
  result, as it is with intercepts. Cancellation is still thrown.
- `RemoteClient` reports the response's status when the error body gives none. It reported 500.
- `RemoteClient` downloads use the `filename*` name when the server sends one.
- `CorrelationId` is the request's trace id when the trace is not sampled, so nested operations share it.
- Directory group names keep their spaces: "Domain Admins" was read as two groups. Groups in one
  claim are separated by commas, or given as a JSON array.
- `updated_at` is read when it is a number of seconds, as OpenID Connect defines it.
- Grant cache settings given after `AddOperationGrants` are no longer ignored.
- Role registries in one process no longer share effective roles.
- The unchecked lookup warning is not logged for a lookup that failed, such as one that found nothing.
- The error for a role hierarchy with unregistered roles names those roles. It named the registered ones.
- The `HasAllRoles` message joins the roles with "and", not "or".
- An unknown `app:` role is rejected whatever the log level.
- XML documentation no longer refers to the retired serverless host.

### Updated

- Updated `Cirreum.Contracts` to 6.4.0, `Cirreum.Exceptions` to 1.2.0 and `Cirreum.Logging.Deferred` to 1.0.123.

## [5.2.1] - 2026-12-14

### Updated

- Updated NuGet packages (.NET 10.0.16 security servicing wave).

## [5.2.0] - 2026-11-29

### Changed

- **Self-scoped operations match the caller's id exactly.** The grant evaluator compared the
  operation's `ExternalId` to the caller's id ignoring case, while the lookup an application
  performs afterwards is normally exact — so caller `abc` passed the check for id `ABC` and could
  be handed a different user's record where two ids differ only by case. The comparison is now
  ordinal. **Behaviour change:** a client that sends the caller's own id in different casing than
  the token carries it (an upper-cased GUID, for example) was allowed and is now denied as
  `NotResourceOwner` unless the caller holds an unrestricted grant. Send the id as issued, or
  leave it unset and let the evaluator fill it in.

### Security

- **Authorization log entries and denial messages identify the caller by id.** Every
  ALLOWED / DENIED entry from the authorization evaluator and the resource access evaluator,
  the authorization log scope, and the "no roles" / "does not have permission" denial messages
  named the caller by `IUserState.Name` alone — a display value that is not unique and that its
  owner can change, so two users with the same name could not be told apart. Entries now read
  `User 'Pat Example' (user-id) was ALLOWED access to '...'` and carry a `UserId` structured
  property beside the existing `UserName`. Queries on `UserName` are unaffected; anything
  matching the full message text needs the id inserted after the name.
- **Control and line-separator characters are removed from the name and id** where they are
  written to those entries and messages, so a display name containing a line break cannot
  forge a second log line.

### Updated

- Updated NuGet packages (.NET 10.0.15 servicing wave): `Cirreum.Contracts` `6.2.0` → `6.2.1`,
  `Cirreum.Logging.Deferred` `1.0.120` → `1.0.121`,
  `Microsoft.Extensions.Configuration.Abstractions` `10.0.14` → `10.0.15`.

## [5.1.1] - 2026-10-26

### Updated

- **`Cirreum.Contracts`** — `6.1.0` → `6.2.0`. Picks up host invocations (`IHostInvocationFactory`, `StartDetached`, the `Cirreum.Host` scheme).

## [5.1.0] - 2026-10-25

### Added

- **Domain-event tag constants on `ConductorTelemetry`:** `DomainEventTypeTag`,
  `DomainEventStrategyTag`, `DomainEventHandlerCountTag`, `DomainEventStatusTag`, and
  `DomainEventCanceledTag`.

### Changed

- **Domain instruments adopt the `cirreum.<area>.*` naming used by every other Cirreum meter.**
  Update dashboards, alerts, and saved queries:

  | Before | After |
  | ------ | ----- |
  | `conductor.operations.total` | `cirreum.conductor.operations` |
  | `conductor.operations.failed` | `cirreum.conductor.operations.failed` |
  | `conductor.operations.canceled` | `cirreum.conductor.operations.canceled` |
  | `conductor.operations.duration` (`ms`) | `cirreum.conductor.operation.duration` (`s`) |
  | `conductor.domain_events.total` | `cirreum.conductor.domain_events` |
  | `conductor.domain_events.failed` | `cirreum.conductor.domain_events.failed` |
  | `conductor.domain_events.no_handlers` | `cirreum.conductor.domain_events.no_handlers` |
  | `conductor.domain_events.duration` (`ms`) | `cirreum.conductor.domain_event.duration` (`s`) |
  | `remote_services.client.requests` | `cirreum.remote_services.client.requests` |
  | `remote_services.client.requests.failed` | `cirreum.remote_services.client.requests.failed` |
  | `remote_services.client.requests.canceled` | `cirreum.remote_services.client.requests.canceled` |
  | `remote_services.client.request.duration` (`ms`) | `cirreum.remote_services.client.request.duration` (`s`) |
  | `cirreum.cache.duration` (`ms`) | `cirreum.cache.operation.duration` (`s`) |

  The `.total` suffix is dropped: a Prometheus exporter appends `_total` to counters, so the old
  names exported as `…_total_total`. Every duration histogram now records seconds, using the shared
  unit and bucket boundaries from `CirreumTelemetry.Histograms`; a query on an old name returns
  nothing rather than values 1000× off. The `ConductorTelemetry` and `CacheTelemetry` constants
  keep their names; their values changed. `CacheTelemetry.RecordOperation` still takes
  milliseconds. `cirreum.cache.operations` is unchanged.
- **`error.type` records the fully qualified exception type** (`System.InvalidOperationException`,
  was `InvalidOperationException`) on Conductor and `RemoteClient` spans and metrics, per the
  OpenTelemetry semantic conventions.
- **Domain-event tags are snake_case:** `domainEvent.type`, `.strategy`, `.handler_count`,
  `.status`, and `.canceled` are now `domain_event.*`. The publish span is named
  `Publish Domain Event` (was `Publish domainEvent`).
- **Operation and `RemoteClient` metrics no longer carry the boolean outcome tags.**
  `operation.succeeded` / `.failed` / `.canceled` and `remote_services.request.succeeded` /
  `.failed` / `.canceled` restated `operation.status` and `remote_services.request.status`; filter
  on the status tag. The `failed` and `canceled` tags remain on the spans.
  `ConductorTelemetry.OperationSucceededTag` remains for compatibility and is not recorded.
- **Canceled domain events carry `domain_event.strategy` and `domain_event.handler_count`,** like
  the success and failure measurements.

### Fixed

- **Conductor metrics are recorded whether or not the dispatch is traced.** Operation and
  domain-event metrics were recorded only when the dispatch or publish span existed. With no
  tracing listener registered no Conductor metrics were emitted at all, and under trace sampling
  the counters and histograms reflected the sampled fraction of traffic only.
- **Cache metrics no longer carry the cache key.** `CacheTelemetry.RecordOperation` tagged
  `cirreum.cache.operations` and `cirreum.cache.duration` with `cirreum.cache.caller`, whose value
  is the cache key. Query keys vary per parameter set and grant keys embed the caller id, so every
  new key opened a new metric series and caller ids were exported to the metrics backend. Cache
  metrics are now tagged with `cirreum.cache.status` and `cirreum.cache.consumer` only.
  `CacheTelemetry.CallerTag` and the `caller` parameter remain for compatibility and are not
  recorded.
- **`RemoteClient` metrics no longer carry the request path.** `url.path` held the endpoint as
  called, so each distinct resource id opened a new series on every `RemoteClient` instrument. The
  path remains on the span.
- **`RemoteClient` starts the HTTP request inside its span.** The request task was created before
  the `HTTP {method}` activity started, so the request ran under the caller's activity — an
  instrumented `HttpClient` span became a sibling of the `RemoteClient` span instead of its child —
  and the recorded duration excluded the synchronous portion of the send. A request that threw
  synchronously also escaped the `Result` handling. The request is now started inside the span and
  the `try` block.
- **`RemoteClient.WithRetryAsync` returns the last failed result instead of throwing
  `NullReferenceException`.** The `RemoteClient` verbs return a failed `Result` rather than throwing,
  so the exception the retry loop rethrew after its final attempt was never recorded, and
  `throw lastException!` threw `null`. Both overloads also retried every failed result — a 404 or a
  validation failure waited 1 s, 2 s, and 4 s, including a delay after the final attempt, before
  failing. A failed result is now retried only when `IsTransient` returns `true` for its error,
  there is no delay after the final attempt, and `maxAttempts` below 1 throws
  `ArgumentOutOfRangeException`.
- **`AddOperationGrants` registers the grant orchestrator as scoped whatever the resolver's
  lifetime.** The `lifetime` argument applied to both the resolver and `OperationGrantFactory`, whose
  in-memory grant cache is meant to last one request. With `ServiceLifetime.Singleton` that cache
  lived for the process: a revoked grant stayed granted until restart, past any L2 expiry or
  invalidation, and concurrent requests shared an unsynchronized dictionary. `lifetime` now applies to
  the resolver only.

### Updated

- Re-pinned `Cirreum.Contracts` `6.0.1` → `6.1.0`, which brings `Cirreum.Kernel` `2.3.0` and its
  `CirreumTelemetry.Histograms`.
- Updated NuGet packages.

## [5.0.1] - 2026-08-29

### Updated

- Re-pinned `Cirreum.Contracts` `5.0.0` → `6.0.0`. No consumed surface changed: the grant
  extension bag is passed straight through from `OperationGrantResult` to `OperationGrant`, so both
  sides moved together, and this package exposes neither type publicly — `OperationGrantFactory`
  and `DefaultOperationGrantAccessor` are internal. An application reads a grant through
  `IOperationGrantAccessor`, which `Cirreum.Contracts` declares.
- Updated NuGet packages.

## [5.0.0] - 2026-08-25

### Breaking

* **`RemoteConnectionBase` moves to `Cirreum.RemoteServices.Connections`**, following the contracts
  it implements (`Cirreum.Contracts` 5.0.0). No member of it changed.

  `Cirreum.RemoteServices` held two features. A remote service is something you call — the exchange
  is the unit of work and the caller always initiates. A remote connection is something you hold
  open — the channel is the unit, it has a lifetime the application observes, and either end may
  speak first. The second is a relationship with a remote service rather than a peer of one, so it
  nests, mirroring `Cirreum.Invocation.Connections` on the inbound side.

  `RemoteClient` and the rest of `Cirreum.RemoteServices` are unchanged. See
  [MIGRATION-v5.md](MIGRATION-v5.md).

### Updated

- `Cirreum.Contracts` 5.0.0.

## [4.3.1] - 2026-08-23

### Updated

- Updated NuGet packages.

## [4.3.0] - 2026-08-23

### Added

* **`RemoteConnectionBase.OnConnectedAsync` / `OnReconnectedAsync`** — protected virtual
  lifecycle hooks, no-ops by default, called after the transport connects and before the
  connection reports `Connected`. `OnReconnectedAsync` gives server-side session state that
  does not survive a transport reconnect — group membership, presence announcements — a named
  place to be restored, instead of each transport implementation inventing one. An exception
  from either hook fails the attempt.

### Fixed

* **`RemoteConnectionBase.TransitionTo` applies its state change atomically.** The transition
  was a read-modify-write on an unsynchronized field. Transports raise state changes from
  transport callbacks and background reconnect loops while a caller may be inside
  `ConnectAsync` or `DisconnectAsync`, so two concurrent transitions could both observe the
  same prior state and each raise `StateChanged` for one logical change. `State` now reads
  through `Volatile.Read` and the swap runs through `Interlocked.Exchange`: every raised event
  reports the state the connection actually moved from, and one logical transition raises one
  event. Concurrent transitions may still raise their events in an order other than the one
  they were applied in; `State` is the authority on the current value.

### Updated

- Updated NuGet packages.

## [4.2.5] - 2026-08-20

### Updated

- Updated NuGet packages.

## [4.2.4] - 2026-08-18

### Updated

- Updated NuGet packages.

## [4.2.3] - 2026-08-17

### Updated

- Updated NuGet packages.

## [4.2.2] - 2026-08-17

### Updated

- Updated NuGet packages.

## [4.2.1] - 2026-08-16

### Updated

- Updated NuGet packages.

## [4.2.0] - 2026-08-04

### Added

- **`ApplicationUserEndpoint.Route`** (`/_cirreum/application-user`) — the framework-owned
  application-user bootstrap route, shared by the server host (which maps it) and the
  WebAssembly client (which calls it) so the two ends cannot drift. The `/_cirreum/` prefix
  is the framework's reserved route namespace. Server mapping and client registration ship
  in the paired `Cirreum.Runtime.Server` / `Cirreum.Runtime.Wasm` releases.

### Updated

- Re-pinned `Cirreum.Contracts` `4.1.0` → `4.2.0` (removes the dormant, never-referenced
  `AuthorizationDenial` record; `DenyCodes` documentation now states codes reach telemetry only).

### Fixed

- **401/403 responses no longer surface raw JSON as the exception message.** `RemoteClient`
  read the denial body as a plain string, so in production `ForbiddenAccessException.Message`
  was a problem-details blob (`{"type":...,"title":"Forbidden",...}`) — which apps surfacing
  `ex.Message` rendered to users. Denial bodies carrying JSON are now parsed and the safe
  `Detail` used; non-JSON bodies (typically empty, from authentication middleware) fall back
  to the raw string, then the reason phrase.

## [4.1.0] - 2026-08-03

### Fixed

- **The disabled-user check no longer reads an absent application user as a disabled one.**
  Callers with no application-user record — operator and machine tracks, where disablement is
  enforced at the identity provider — were denied `USER_DISABLED` on every grantable
  operation, before `ShouldBypassAsync` could grant them anything. The check now denies only
  on an explicit `IsEnabled = false` and ignores application-user load state entirely.
- **Disabled users whose type does not implement `IOwnedApplicationUser` are now denied.** The
  check pattern-matched the owned interface before reading `IsEnabled`, which is declared on
  `IApplicationUser`, so apps with no owner dimension on their user type were never covered.

### Changed

- **The disabled-user check moved from `OperationGrantEvaluator` to
  `DefaultAuthorizationEvaluator`**, where it runs immediately after the authentication check
  for every authorizable object. It previously ran only for operations implementing a
  `IGrantable*Base` interface, so a disabled user retained full access to every non-grantable
  operation. ⚠️ **Disabled callers who reach non-grantable operations today will be denied
  after upgrade.** Apps that disable a user by stripping their roles will also see the denial
  reason change from `has no assigned roles` to `User is disabled.` — the disabled gate now
  runs ahead of the no-roles gate so the specific fact wins.
- `USER_DISABLED` remains the deny code and the span reason, and the denial remains a 403
  `ForbiddenAccessException`.
- **The four preflight gates now record decisions.** Authentication, application-user,
  roles, and authorizer-presence denials report `stage = preflight` with their own step and a
  `DenyCodes` reason, so they appear on `cirreum.authz.decisions` for the first time. ⚠️ Their
  reason values change with them: `"unauthenticated"` → `AUTHENTICATION_REQUIRED`,
  `"no-roles"` → `NO_ROLES_ASSIGNED`, `"no-authorizers"` → `NO_AUTHORIZERS_REGISTERED`,
  `"error"` → `EVALUATION_ERROR`. **Queries matching the old lowercase values will go quiet.**
- **Constraint, object-authorizer, and policy denials now set a reason on the span.** They
  recorded a reason to the decisions counter but passed only `denyStage` to the duration call,
  and `RecordDecision` tags no activity — so those spans carried `decision=deny` with no
  reason at all. Grant denials gain the same, having passed no reason either.
- Denials with no `ErrorCode` report `DenyCodes.Unknown` rather than a `"UNKNOWN"` literal.

### Added

- **Six tests covering the disabled-user gate**, which previously had none: loaded-with-null
  passes through to grant resolution, enabled and disabled owned users, an enabled and a
  disabled user whose type is not owned, enforcement on a non-grantable operation, and the
  disabled reason winning over the no-roles reason.

### Updated

- Re-pinned `Cirreum.Contracts` `4.0.1` → `4.1.0`, which carries the `preflight` stage, its four
  steps, and the deny codes this release reports against.

## [4.0.1] - 2026-07-31

### Updated

- Re-pinned `Cirreum.Contracts` `4.0.0` → `4.0.1` (carries `Cirreum.Kernel` 2.0.1, the
  documentation-only patch completing the records-only grant semantics wave bottom-up).

## [4.0.0] - 2026-07-31

### Breaking

- **The grant-factory orchestrator no longer merges an implicit home owner into the granted
  set.** Cold-path resolution is now `ResolveGrantsAsync` alone: an empty granted owner set is
  `Denied`, with no identity-derived fallback. Home-company membership access is expressed as a
  grant record (e.g., a company-self-grant row) — permission-scoped, revocable, and auditable
  like every other grant. ⚠️ **Apps must seed home grant rows BEFORE upgrading or tenant users
  fail closed** — see `MIGRATION-v4.md` and the paired `Cirreum.Contracts` 4.0.0 release, which
  removes `IOperationGrantProvider.ResolveHomeOwnerAsync`.

### Added

- **Dispatch-level regression test for records-only home semantics**: a caller whose
  `ApplicationUser` carries a home `OwnerId` but holds zero grant records is denied, and no
  owner is stamped. Fails loud if an implicit home-owner merge ever returns.

### Updated

- Re-pinned `Cirreum.Contracts` `3.0.0` → `4.0.0`.

## [3.0.0] - 2026-07-30

### Breaking

- **`IPolicyValidator` → `IPolicyAuthorizer`, and its `ValidateAsync` → `EvaluateAsync`.** The
  Stage 3 extension point performs authorization — it runs inside the authorization evaluator,
  denies with `ForbiddenAccessException`, and participates in deny telemetry — while "validator"
  in Cirreum means FluentValidation property validation (the Conductor `Validation` intercept's
  stage). The framework's own registration code already called these "policy authorizers"; the
  public surface now agrees. `PolicyName`, `Order`, `SupportedRuntimeTypes`, `AppliesTo`, and all
  evaluation semantics are unchanged. See `MIGRATION-v3.md`.
- **`AttributeValidatorBase<TAttribute>` → `AttributePolicyAuthorizerBase<TAttribute>`** — the
  attribute-gated policy-authorizer base was never a validator. The file also leaves the
  `Authorization\Validators` folder (home of the genuine property validators); its namespace was
  already `Cirreum.Authorization` and does not change.
- Stage 3 deny telemetry emits step `policy-authorizer` (was `policy-validator`) via the paired
  `Cirreum.Contracts` 3.0.0 rename.

### Updated

- Re-pinned `Cirreum.Contracts` `2.0.1` → `3.0.0` (the paired `StepPolicyAuthorizer` telemetry
  rename).

### Fixed

- **`ResourceAccessEvaluator.CheckAsync(resourceId, …)` resolves the caller before any provider
  I/O, and the not-found path is a pure `Result` path.** Previously the resource-not-found branch
  called `ResolveCaller()` after the provider fetch, binding a `userState` it never consumed — the
  call's only effect was an invariant throw placed where the block's job is to return a failed
  `Result`. The caller resolution is now hoisted to the top of the overload (contextless misuse
  fails fast before touching the provider, consistent with the other entry points), and the
  not-found denial now writes the same `LogResourceAccessDenied` log line as every other deny path
  (previously telemetry-only).

## [2.0.1] - 2026-07-30

### Security

- **Operation-level authorization is enforced again — the `Authorization<,>` intercept is
  registered in the Conductor default pipeline.** The 2.0.0 spine shipped without it:
  `ConductorOptionsBuilder.ConfigureIntercepts` registered only `Validation`,
  `HandlerPerformance`, and `QueryCaching`, deferring the authorization intercepts to a "runtime
  composition layer" that was never built (a comment left over from the pre-reset plan in which
  the intercept belonged to the since-dissolved Authorization track). The effect was fail-open:
  every `IAuthorizableOperationBase` dispatch proceeded straight to its handler — authorizer
  role/claim rules, the Stage 1 grant gate (including `OwnerId` auto-stamping), authorization
  constraints, and policy validators were all silently skipped, with no error, log, or telemetry.
  The default pipeline is now `Validation → Authorization → GrantedLookupAudit → [custom] →
  HandlerPerformance → QueryCaching`, restoring the pre-reset composition and order.
  `Authorization<,>` moved in from `Cirreum.Contracts` to live beside the evaluator it invokes
  and the builder that registers it.
- **`GrantedLookupAudit<,>` (the Pattern C post-fetch ownership audit) is registered as well** —
  it was orphaned by the same omission, so null-`OwnerId` lookup auditing never ran either.
- **Boot-time hard-fail guards against recurrence.** `AddDomainServices` now throws at
  composition time if the default pipeline is ever missing the `Authorization<,>` intercept, and
  reports authorizable operations that no authorizer, grant surface, constraint, or policy
  validator could ever pass (always-deny dead operations) through the deferred startup log —
  which the server runtime converts into a boot failure.

### Fixed

- `AddDomainServices` registers the default `IAuthorizationEvaluator` itself (`TryAdd`,
  idempotent with the host runtimes' existing calls), so the opinionated composition path is
  self-contained instead of relying on every host to call `AddDefaultAuthorizationEvaluator`
  first.

### Updated

- Re-pinned `Cirreum.Contracts` `2.0.0` → `2.0.1`, which removes the orphaned internal intercept
  this release re-homes and documents the home-owner merge semantics.
- Added `Cirreum.Logging.Deferred` `1.0.116` (deferred startup-log reporting for the new
  boot-time validation).

## [2.0.0] - 2026-07-26

### Updated

- Re-pinned `Cirreum.Contracts` → `2.0.0` and `Cirreum.Kernel` → `2.0.0`, which carry the marker rename this release follows.

### Changed

- **Conductor domain-event metrics renamed**, and an inconsistency with the operation instruments
  corrected at the same time:

  | Before | After |
  |---|---|
  | `conductor.notifications.total` | `conductor.domain_events.total` |
  | `conductor.notifications.failed.total` | `conductor.domain_events.failed` |
  | `conductor.notifications.no_handlers.total` | `conductor.domain_events.no_handlers` |
  | `conductor.notifications.duration` | `conductor.domain_events.duration` |

  Note `.failed.total` → `.failed`: the operation instruments have always been
  `conductor.operations.failed` / `.canceled`, so the domain-event pair were the outliers. All four
  are now constants on `ConductorTelemetry` beside the operation metrics rather than inline
  literals, so the next rename is a compile-time reference instead of a search. Dashboards, alerts,
  and saved queries bound to the old names need updating.
- **Conductor's publish/subscribe markers are renamed** — `INotification` → `IDomainEvent`,
  `INotificationHandler<T>` → `IDomainEventHandler<T>` — following `Cirreum.Kernel` 2.0.0.
  Cirreum used "notification" for two unrelated concepts: in-application publish/subscribe, and
  the human-facing state family a client binds to in order to show a person something.
  `IDomainEvent` names the first for what it is; "notification" now refers only to the second.

  **`INotificationState` and `IScopedNotificationState` keep their names** — they are the
  human-facing concept, and preserving that separation is the point of the rename. A project-wide
  find/replace of "Notification" will destroy it.

### Fixed

- `ClaimsUserProfileEnricher` now resolves the `DisplayName` name rung through the identity's
  configured name claim type instead of the literal `"name"` claim. A provisioned `customName`
  is canonicalized client-side onto `ClaimsIdentity.NameClaimType`, so an application that
  configured a name claim type other than `"name"` had its provisioned name skipped, and
  `DisplayName` fell through to the `GivenName` + `FamilyName` composite (or to `null`). Apps on
  the default `"name"` claim type are unaffected. Whitespace-only name claims still fall through
  to the composite, as before.

## [1.3.1] - 2026-07-24

### Updated

- Updated NuGet packages.

## [1.3.0] - 2026-07-24

### Added

- `ClaimsUserProfileEnricher` now consolidates `UserProfile.DisplayName` from claims alone:
  `Nickname` (from the `nickname` claim), then the `name` claim, then a `GivenName` +
  `FamilyName` composite — whichever is available first. `Nickname` goes first because
  `UserProfile.Name` is already resolved from the `name` claim at construction, so trying
  `name` first for `DisplayName` would just duplicate `Name`. The step is fill-only (`??=`),
  so a richer, provider-specific enrichment that runs before or after it (e.g. Microsoft Graph
  in `Cirreum.Runtime.Wasm.Msal`) may still take the slot with its own value; correctness does
  not depend on enrichment order. Previously `DisplayName` was only ever set by Graph
  enrichment, so any client without it (every `Cirreum.Runtime.Wasm.Oidc` app) saw a
  permanently-`null` `DisplayName` regardless of what the token carried.

## [1.2.7] - 2026-07-20

### Updated

- Updated NuGet packages.

## [1.2.6] - 2026-07-19

### Updated

- Updated NuGet packages.

## [1.2.5] - 2026-07-07

### Updated

- Updated NuGet packages. *(Entry backfilled — the 1.2.2–1.2.5 dependency-bump releases shipped
  without changelog entries.)*

## [1.2.4] - 2026-07-05

### Updated

- Updated NuGet packages. *(Entry backfilled.)*

## [1.2.3] - 2026-07-05

### Updated

- Updated NuGet packages. *(Entry backfilled.)*

## [1.2.2] - 2026-07-05

### Updated

- Updated NuGet packages. *(Entry backfilled.)*

## [1.2.1] - 2026-07-05

### Added

- `GrantsInvalidatedCacheHandler` — the framework-shipped consumer of Kernel's `GrantsInvalidated` auth event, registered automatically wherever grant authorization is registered. Calls `IOperationGrantCacheInvalidator.InvalidateCallerAsync` for the subject only — `InvalidateFeatureAsync` is a different, broader operation (evicts across every caller for a feature, not just this subject) and is never invoked from this handler. Part of ADR-0027's auth-event delivery wave; won't receive events until `Cirreum.Runtime.Authentication`'s in-process publisher (ADR-0025) ships. *(Entry backfilled — this shipped in 1.2.1 but was left under Unreleased at release time.)*

### Updated

- Re-pinned `Cirreum.Contracts` `1.2.0` → `1.2.1`.

## [1.2.0] - 2026-07-04

### Added

- **`ClaimsUserProfileEnricher`** — the default claims-based `IUserProfileEnricher` implementation, relocated here from `Cirreum.AuthenticationProvider`, alongside its interface counterpart `IUserProfileEnrichmentBuilder` (now in `Cirreum.Contracts 1.2.0`). Same reasoning as `UserPresenceBuilder`'s existing placement here: host-agnostic profile enrichment belongs in the spine, not the Authentication feature track.

### Changed

- Re-pinned `Cirreum.Contracts` `1.1.1` → `1.2.0`.

## [1.1.2] - 2026-07-04

### Fixed

- **`IUserPresenceBuilder.AddPresenceService<T>(refreshInterval)` actually ships now.** This convenience registration (browser-only; registers the presence service scoped + configures `UserPresenceMonitorOptions.RefreshInterval` via `PostConfigure`) lived in legacy `Cirreum.Core 5.x` but was never ported when `IUserPresenceBuilder`/`UserPresenceBuilder` moved to Contracts/Domain during the foundation reset — silently blocking `Cirreum.Graph.Provider`'s cutover off `Cirreum.Core`. Ported verbatim as an extension method alongside `UserPresenceBuilder` (same namespace, same behavior).

## [1.1.1] - 2026-07-03

### Changed

- **Code-first cache provider selection.** `AddCirreumCaching` now registers the settings + a no-op
  default only; choose a provider explicitly via `AddInMemoryCacheService()` (or an infrastructure
  package's `Add*CacheService`). A new public `AddCacheService(factory)` helper lets provider packages
  set the active `ICacheService` (with telemetry + keyed consumers), *replacing* any prior registration,
  so it works in any order after `AddCirreumCaching` / `AddDomainServices`. Also removes the internal
  `QueryCachingDiagnostics` misconfiguration warning — obsolete now that there is no provider enum to
  mismatch and no register-order trap. Re-pins `Cirreum.Contracts` `1.1.0` → `1.1.1`.
- Renamed `CacheExpirationSettings` → `CacheExpirationPolicy` and adopted the
  `Cirreum.Caching.Configuration` namespace for `CacheSettings` / `CacheExpirationOverride` (follows
  `Cirreum.Contracts` 1.1.1).

### Fixed

- `InMemoryCacheService` opportunistically evicts expired entries via a single-sweeper pass (triggered on
  cache misses), so a high-cardinality key that expires and is never re-requested no longer lingers
  indefinitely. `RemoveByTagsAsync` now evicts in a single dictionary scan (was one full scan per tag),
  with a null-guard and value-checked removal.

> Breaking, shipped as a pre-adoption patch (1.1.1) via `-AllowBreakingPatch`. Apps that selected a cache
> provider via `Cirreum:Cache:Provider` must now call the matching `Add*CacheService` (in-memory is
> `AddInMemoryCacheService()`).

## [1.1.0] - 2026-06-05

### Changed

- Bumped `Cirreum.Contracts` `1.0.0` → `1.1.0` and `Cirreum.Exceptions` `1.0.4` → `1.1.0`.
  Together these bring `Cirreum.Result` `2.0.0` into Domain's dependency closure,
  which fixes the `Result`/`Result<T>` System.Text.Json round-trip — the
  `QueryCaching` intercept can now cache a `Result` through a serializing cache
  provider without a serialized success deserializing back as a failure. Also
  surfaces `Cirreum.Exceptions` `1.1.0`'s `IErrorState` opt-in, so a
  `NotFoundException` failure carries its keys across the round-trip onto
  `SurrogateResultException.State`. Domain's own public surface is unchanged;
  consumers that use the re-exposed `Cirreum.Result` pagination types should review
  the `Cirreum.Result` 2.0.0 migration notes.

## [1.0.0] - 2026-06-04

### Added

- Initial release. Cirreum.Domain is the default implementation of the Cirreum domain-centric application model, established as part of the **Cirreum 1.0 Foundation Reset** wave.
- Absorbs cross-host concrete implementations from former `Cirreum.Core 5.x`:
  - **Conductor concretes** — `Dispatcher`, `Publisher` + `Publisher.Logger`, `PublisherStrategy`, `ConductorBuilder`, intercepts (`HandlerPerformance`, `QueryCaching`, `Validation`), `Internal/*` pipeline machinery, telemetry, logging, `ConductorOptionsBuilder`
  - **Caching concretes** — `InMemoryCacheService`, `InstrumentedCacheService`, `NoCacheService`, `CacheTelemetry`
  - **State concretes** — `ScopedNotificationState`
  - **Presence concretes** — `UserPresenceBuilder`
  - **RemoteServices concretes** — `RemoteClient`, `RemoteClientLogging`, `RemoteClientTelemetry`, `RemoteConnectionBase`
  - **FileSystem concretes** — `FileSystemUtils`, CSV implementations
  - **Extensions** — `ResultExtensions` (FluentValidation → Result glue), `SystemIOExtensions`, format helpers
  - **Authorization concretes** — `DefaultAuthorizationEvaluator`, `DefaultAuthorizationContextAccessor`, `AuthorizationRoleRegistryBase`, `RoleDefinitionScanner`, operation-grant accessor/factory/evaluator + grant cache machinery, `ResourceAccessEvaluator`, the FluentValidation-based validation subsystem (`IPolicyValidator`, `IAuthorizationConstraint`, `AuthorizerBase`, `AttributeValidatorBase`, `Has*Validator` family), and authorization diagnostics
- The default implementation of the cross-host triad: `Cirreum.Kernel` → `Cirreum.Contracts` → `Cirreum.Domain`.
- References `Cirreum.Contracts` for the abstractions and `Cirreum.Kernel` for foundational types (published packages).

### Migration

Apps consuming concrete impls from `Cirreum.Core 5.x` migrate by installing `Cirreum.Domain` (typically transitive through the runtime package for your host). Namespace `Cirreum.Conductor.*`, `Cirreum.Caching.*`, `Cirreum.State.*`, `Cirreum.Presence.*`, `Cirreum.RemoteServices.*`, `Cirreum.FileSystem.*` preserved.
