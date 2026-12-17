# Account lifecycle and service consistency

Status: implemented 2026-12-17, with permanent-erasure/retention policy still open. The [social graph](SOCIAL_GRAPH.md) increment extends the same live-eligibility and service-credential model; see [CONFIGURATION.md](CONFIGURATION.md) for every setting and [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md) for the current API/worker surface.

## Purpose and implementation order

This work supports the stability, security and maintainability of the final social platform. It is not required to demonstrate the existing local registration, sign-in and private-profile flow. Demo readiness does not imply that these final-product controls are complete. Keep the architecture and tests suitable for production implementation; do not introduce temporary security bypasses for the demo.

The implemented order was:

1. Identity-owned account states, versioned transitions and tests for lifecycle rules.
2. Internal eligibility/status contracts and separate OAuth client-credentials identities for service callers, with replaceable test adapters.
3. Live eligibility enforcement and invalidation of obsolete sessions/tokens, including reactivation behavior and authority outages.
4. RabbitMQ deployment, transactional Identity outbox dispatch and idempotent consumer inboxes/projections.
5. Operator suspension/reactivation commands and password-confirmed self-service deletion requests.
6. Integrated security, concurrency, outage, restart, replay and recovery verification.

These controls are one part of final-product readiness. The broader roadmap still requires visibility enforcement across future social services, broader observability, distributed abuse controls and measured performance/recovery behavior. Changes to architecture follow evidence; avoiding future refactoring is not guaranteed.

## Delivery status

Current implementation (2026-12-17):

- Identity owns `Active`/`Suspended`/`DeletionRequested`, a monotonic `AccountVersion`, and terminal deletion-requested behavior. Existing accounts migrated as `Active` at version 1.
- Issued user tokens carry `ourspace:account_version`; Identity login/authorize/token grants reject non-active, unconfirmed or stale-version accounts.
- Internal service contracts: `GET /internal/v1/accounts/{accountId}/eligibility?accountVersion=N` and `GET /internal/v1/accounts/{accountId}/status`. Responses contain only account ID, status, version and derived eligibility; never email/password data.
- Separate client-credentials clients: `ourspace-profiles-service`, `ourspace-bff-service`, `ourspace-social-graph-service` (scope `ourspace.account-eligibility`, audience `ourspace.identity`). Browser and worker clients cannot obtain the service scope.
- Profiles, BFF and Social Graph use explicit eligibility ports with HTTP adapters that cache only service access tokens until shortly before expiry; test hosts replace the ports with fakes. Eligibility decisions themselves are never cached.
- Every private Profiles operation authorizes through `ProfileAccess`: live eligibility + account-version check before ownership/action; missing, inactive, unconfirmed or stale accounts receive 401, unavailable authority receives 503. Private BFF routes enforce the same check; ineligible/stale sessions are removed (401) and outage preserves the otherwise-valid session (503).
- Social Graph uses live eligibility for callers and the status endpoint for request targets (Active + confirmed); unavailable authority fails closed with 503.
- Identity commits account state/version, SecurityStamp rotation, protocol-grant revocation and an outbox event in one transaction. A background dispatcher publishes persistent messages with publisher confirms and marks rows processed only after confirmation.
- Profiles and BFF consume separate durable queues with inbox deduplication, version cursors and atomic projection updates. Profiles hides `Suspended` and `DeletionRequested` profiles from public delivery and restores visibility on `Active`; BFF removes only sessions older than the incoming event version.
- Operator commands (`--suspend-account`, `--reactivate-account`, `--replay-outbox`) and self-service password-confirmed, CSRF-protected deletion are implemented.
- Deployment uses TLS-only RabbitMQ (port 5671), persistent broker data, least-privilege publisher/consumer users and admin-only topology provisioning. Local backup format version 3 includes all databases and broker state.

Historical first-increment note: the one-active-profile migration preserved historical duplicate profiles as archived rows, keeping the oldest active profile (equal timestamps ordered by profile ID); archived rows are excluded from lookups and not automatically reactivated. The PostgreSQL backend gate now covers **80 unit tests + 84 integration tests** (2026-12-17), including the lifecycle/social-graph/browser scenarios.

## Ownership and relationships

Identity owns accounts, lifecycle state/version, password/security stamps, protocol grants and lifecycle outbox rows. Profiles owns profile rows and its local status projection. The BFF owns browser sessions and its local status/session-version projection. Social Graph owns friendships/requests/blocks in its own database. There are no cross-database foreign keys, joins or application credentials granting access to another service's tables.

Profile cardinality is one active profile per account, enforced by a PostgreSQL filtered unique index on `OwnerId` where `IsArchived` is false. Duplicate creation returns 409. Profile creation and its internal outbox row commit together; general feed-event dispatch for profile records is not implemented yet.

## Approved lifecycle behavior

| State                      | Sign-in                                  | Private operations | Public profile visibility                    | Data                              |
| -------------------------- | ---------------------------------------- | ------------------ | -------------------------------------------- | --------------------------------- |
| Active and email confirmed | Allowed, subject to ordinary auth checks | Allowed for owner  | Eligible (subject to publication/moderation) | Retained                          |
| Suspended                  | Blocked                                  | Blocked            | Hidden                                       | Retained                          |
| Deletion requested         | Blocked                                  | Blocked            | Hidden                                       | Retained pending erasure workflow |

Suspension is reversible by an operator. Deletion requested is terminal for this milestone; cancellation and permanent erasure require a separate retention/recovery decision. Password reset never reactivates a suspended account. Self-service deletion requires a signed-in account, password confirmation and CSRF protection.

Every eligibility-changing operation increments the monotonic account version. Returning an account to Active does not restore sessions issued before suspension. Changes require an expected version and reject concurrent stale operator actions; repeating the already-applied transition is idempotent.

## Authoritative checks

The service clients use OAuth client credentials (`grant_type=client_credentials`) at `<Identity:Issuer>/connect/token` with `scope=ourspace.account-eligibility`, then call Identity with bearer tokens. Identity validates audience `ourspace.identity`, scope, client ID and `sub == client_id`, and restricts the internal policy to the three service clients. The browser client (`ourspace-bff`) requests user scopes (`openid profile offline_access ourspace.profiles ourspace.social-graph`); the worker client (`ourspace-worker`) requests only `ourspace.worker`.

Internal endpoint behavior:

- `GET /internal/v1/accounts/{accountId}/eligibility?accountVersion=N`: requires positive `accountVersion`; returns 404 for unknown account, 400 for missing/invalid version, otherwise 200 `{accountId, status, version, eligible}` where `eligible = Active + EmailConfirmed + version == N`.
- `GET /internal/v1/accounts/{accountId}/status`: no caller version query; returns 404 for unknown account, 200 snapshot with `eligible = Active + EmailConfirmed` for existing accounts.

Private operations check current eligibility and the caller's account version. Missing/inactive/unconfirmed/stale accounts deny; unavailable authority returns 503 without granting access or deleting otherwise-valid sessions. There is no distributed transaction between the live check and a service commit; an operation already in flight may finish as suspension occurs. Delivery checks and consumers still prevent subsequent exposure. Stronger in-flight cancellation would require another protocol and explicit research.

## Durable events

### Wire contract

Protocol constants (`services/shared/OurSpace.Hosting/AccountLifecycleEvents.cs`):

| Item                         | Value                                                                        |
| ---------------------------- | ---------------------------------------------------------------------------- |
| Exchange                     | `ourspace.account-lifecycle` (durable topic)                                 |
| Routing key                  | `account.status-changed`                                                     |
| Event type                   | `identity.account-status-changed.v1`                                         |
| Schema version / producer    | `1` / `identity`                                                             |
| Profiles queue               | `ourspace.profiles.account-lifecycle`                                        |
| BFF queue                    | `ourspace.bff.account-lifecycle`                                             |
| Retry / dead-letter suffixes | `.retry` / `.dead` (for example `ourspace.profiles.account-lifecycle.retry`) |

Event body is JSON (camelCase, UTF-8) with the envelope:

```json
{
  "eventId": "00000000-0000-0000-0000-000000000000",
  "eventType": "identity.account-status-changed.v1",
  "schemaVersion": 1,
  "producer": "identity",
  "accountId": "00000000-0000-0000-0000-000000000000",
  "accountVersion": 2,
  "occurredAt": "2026-12-17T00:00:00Z",
  "correlationId": "trace-or-caller-id",
  "causationId": null,
  "status": "Suspended"
}
```

- Allowed `status` values: `Active`, `Suspended`, `DeletionRequested`. Account ID/version/status are the only domain payload; no credentials or personal data.
- AMQP message properties: `content_type=application/json`, persistent delivery, `message_id=eventId`, `correlation_id`, `type=eventType`, `app_id=producer`, timestamp = occurrence time. Publisher uses publisher confirms and marks the outbox row processed only after confirmation; an uncertain ack can cause redelivery (at least once).
- Outbox dispatcher selects pending rows ordered by `OccurredAt, EventId` in batches (`Outbox:BatchSize` default 50), increments `AttemptCount`/`LastAttemptAt`, sets `LastError` (truncated to 2000 chars) on failure and leaves rows pending for retry; poll interval default 1000 ms.

### Consumption, retries and replay

- Each consumer has a durable queue bound to the exchange/routing key plus a `.retry` queue (declared with dead-letter exchange `""` and routing key equal to the main queue; retried messages are republished there with per-message expiration `RetryDelayMilliseconds`, then expire back to the main queue) and a `.dead` queue. Broker topology is created by the migration admin job; each consumer user has no configure permission and can write/read only its own three queues.
- Consumer delivery handles JSON parse/envelope/shape validation. Malformed or unsupported events go directly to `.dead`; transient exceptions retry up to `MaxRetries` (default 5) with `x-retry-count`/`x-error` headers before dead-lettering; prefetch defaults to 10; the consumer reconnects with a one-second delay on broker failures and acknowledges only after durable handling.
- Profiles records the event ID in `AccountLifecycleInboxMessages` and updates `AccountStatusProjections` only when no projection exists or incoming `AccountVersion` is newer; inbox + projection commit atomically, then the message is acked. Projection status hides both `Suspended` and `DeletionRequested` public profiles and restores on `Active`.
- BFF records the same inbox/projection atomically and, when an event is applied, deletes sessions for that account whose captured `AccountVersion` is lower than the event version. A delayed event cannot remove a session issued after reactivation. Older/equal-version events are recorded as seen but do not overwrite newer projections or delete newer sessions.
- `docker compose -f infra/compose.yml run --rm --no-deps identity --replay-outbox` calls `ReplayAllAsync`, re-publishing every retained outbox row without changing processed state. Consumers deduplicate event IDs and reject stale versions, making replay safe for projection rebuild; clearing stale projection/inbox state before replay is an operator recovery action. There is no separate HTTP projection-rebuild endpoint.

## Account forms and operator commands

Identity account routes (antiforgery-protected forms unless GET):

- `GET/POST /account/register` — public registration; generic response; sends confirmation email only when eligible.
- `GET/POST /account/confirm` — confirm email token.
- `GET/POST /account/login` — confirmed Active accounts only; preserves safe local return URL and lockout feedback.
- `GET/POST /account/forgot` — generic recovery response; sends reset link for confirmed accounts.
- `GET/POST /account/reset` — reset password, clear lockout/failed attempts and revoke protocol grants.
- `GET/POST /account/delete` — signed-in Active account only; password confirmation required; transitions to `DeletionRequested` through the same versioned lifecycle service, revokes grants/rotates stamp/outbox, signs out Identity cookie and returns a deletion-requested page. A `DeletionRequested` account sees the already-requested page; unauthenticated GET redirects to Identity login with local return URL.
- `GET /connect/authorize`, `POST /connect/token` (client credentials + authorization code/PKCE), `GET/POST /connect/logout` — OpenIddict protocol endpoints.
- `GET /` redirects to the BFF origin; health probes `/health/live`, `/health/ready`.
- BFF helper `GET /bff/account/delete?locale=` redirects to Identity `/account/delete` preserving `en`/`ro` locale.

Operator CLI (run inside the Identity container or `dotnet run` with the Identity project/configuration):

```text
--suspend-account <account-guid> --expected-version <n> [--correlation-id <id>]
--reactivate-account <account-guid> --expected-version <n> [--correlation-id <id>]
--replay-outbox
```

- Action and expected version are required; correlation ID is optional 1–100 printable characters. Unknown/missing/malformed arguments exit code 2 with usage; transition conflicts/terminal errors/DB errors exit code 1 with a clear message; success exits 0 and prints `Account <id> status=<Status> version=<n> changed=<true|false>`. Repeating the already-applied state is idempotent (`changed=false`, exit 0). These are explicit local commands, never HTTP admin endpoints.
- Replay cannot be combined with operator action arguments and exits nonzero with an error if both are requested.

## Deployment and verification

- RabbitMQ pinned `4.2-management-alpine` with persistent volume, TLS-only AMQP on 5671 (no 5672 listener), generated local CA certificate, least-privilege users and admin credentials restricted to broker/migration configuration. Local deployment upgrade preserves existing passwords/keys/CA and adds missing secrets/settings additively.
- `scripts/test-docker.mjs` verifies TLS listener, permissions, tenant queues/consumers, live Identity outbox→Profiles/BFF projection propagation, operator suspend/reactivate, old-cookie replay rejection, self-service deletion and projection updates, plus backup/restore and runtime-role privilege flags.
- Backend tests cover duplicate/out-of-order events, consumer rollback, publisher uncertainty, poison messages, bounded retries, dead-letter queues, broker restart/reconnect, replay, real PostgreSQL projections and real browser authentication. The full gate on 2026-12-17 passed 80 unit + 84 integration tests, warning-free build/analyzers and formatting; the runtime gate passed 108 unit + 31 spike + 2 browser tests.
- Still pending: permanent erasure/retention period, cancellation/terminal-deletion policy, and how deletion propagates to service-owned social graph/profile data (retain, anonymize, or erase) once that policy is chosen. Do not describe deletion-requested accounts as permanently erased.

References: [RabbitMQ acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms), [OpenIddict flow selection](https://documentation.openiddict.com/guides/choosing-the-right-flow.html).
