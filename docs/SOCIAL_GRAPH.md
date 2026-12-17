# Social graph service

Status: implemented 2026-12-17 from the approved social-graph baseline. It precedes content ownership, feed and messaging in the social-platform roadmap.

## Approved behavior

1. One pending friend request exists per unordered account pair. Sending a request while the reverse request is pending auto-accepts it and establishes the friendship.
2. Friend requests and friend lists are visible only to their participants. Another account receives the same 404 response as for a missing request or relationship.
3. Requests require an Active, confirmed target account verified live through Identity.
4. Either participant can remove a friendship.
5. Blocks are stored one-directionally but block both directions. Blocking removes an existing friendship, cancels pending requests between the pair and prevents future requests. Unblocking does not restore a friendship.
6. State changes and outbox events commit in one local PostgreSQL transaction while authorization uses live Identity eligibility checks.

The caller-visible relationship response deliberately does not disclose whether the other account has blocked the caller. Blocked actions return the same generic forbidden response.

## Service boundary

`services/social-graph` owns `FriendRequests`, `Friendships`, `UserBlocks` and `GraphOutboxMessages` in its own PostgreSQL database (`ourspace_social_graph` locally). It has Domain, Application, Infrastructure and API projects:

- Domain: canonical unordered pairs, one-way pending-request transitions and validation rules.
- Application: private use cases (`GraphOperations`), caller/target authorization (`GraphAccess`), store and Identity contracts.
- Infrastructure: EF Core persistence/migration, Identity HTTP adapter and RabbitMQ event publisher.
- API: JWT-protected `/api/v1/social-graph` endpoints, exception-to-Problem-Details mapping and the outbox dispatcher.

Every pair-scoped write acquires a PostgreSQL advisory transaction lock for the unordered pair before rechecking state. This serializes concurrent reverse requests, accepts, removals and blocks on the same pair; the database also enforces unique pending-request, friendship and block constraints.

## API contract

All routes require a valid user token for audience `ourspace.social-graph`. The bearer token is issued to the browser client with the `ourspace.social-graph` scope and forwarded by the BFF; the graph API still performs live eligibility checks.

| Method and path                                                 | Behavior                                                                                           |
| --------------------------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| `POST /api/v1/social-graph/friend-requests` `{addresseeId}`     | Send or re-send a pending request. Reverse pending request returns `accepted` with `friendshipId`. |
| `GET /api/v1/social-graph/friend-requests/incoming`             | Caller's pending incoming requests.                                                                |
| `GET /api/v1/social-graph/friend-requests/outgoing`             | Caller's pending outgoing requests.                                                                |
| `POST /api/v1/social-graph/friend-requests/{requestId}/accept`  | Addressee accepts a pending request and creates the friendship.                                    |
| `POST /api/v1/social-graph/friend-requests/{requestId}/decline` | Addressee declines a pending request.                                                              |
| `POST /api/v1/social-graph/friend-requests/{requestId}/cancel`  | Requester cancels a pending request.                                                               |
| `GET /api/v1/social-graph/friends`                              | Caller's accepted friendships.                                                                     |
| `DELETE /api/v1/social-graph/friends/{friendId}`                | Either friend removes the friendship; missing relationships are idempotent 204.                    |
| `GET /api/v1/social-graph/blocks`                               | Blocks created by the caller only.                                                                 |
| `POST /api/v1/social-graph/blocks/{blockedId}`                  | Create a block; idempotent for the blocker.                                                        |
| `DELETE /api/v1/social-graph/blocks/{blockedId}`                | Remove the caller's block; idempotent 204.                                                         |
| `GET /api/v1/social-graph/relationships/{otherId}`              | Caller-visible friendship/pending/blocked-by-caller flags.                                         |
| `POST /api/v1/social-graph/relationships/batch`                 | Batch relationship flags for up to 100 search-result account IDs (`{accountIds}`).                 |

### Request/response DTO fields

All JSON is camelCase, UUIDs are strings and timestamps are UTC ISO-8601. Unknown/malformed request fields return a validation/400 problem.

| DTO                                        | Fields                                                                                                                                                                                                                                                                                |
| ------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `SendFriendRequestRequest`                 | `{addresseeId: uuid}` (required, nonempty). Response `SendFriendRequestResponse`: `{requestId, status: pending or accepted, friendshipId?}`. Sending again while same-direction request is pending returns the same pending request; reverse pending returns `accepted` + friendship. |
| `FriendRequestResponse` (list/item/action) | `{id, requesterId, addresseeId, status: pending or accepted or declined or cancelled, createdAt, respondedAt?}`. Lists contain only the caller's pending incoming/outgoing requests.                                                                                                  |
| `AcceptFriendRequestResponse`              | `{requestId, friendshipId, friendId, since}`.                                                                                                                                                                                                                                         |
| `FriendResponse`                           | `{friendshipId, friendId, since}` for the caller's accepted friendships.                                                                                                                                                                                                              |
| `BlockResponse`                            | `{blockId, blockedId, since}` for blocks created by the caller.                                                                                                                                                                                                                       |
| `RelationshipResponse`                     | `{userId, isFriend, pendingIncoming, pendingOutgoing, blockedByMe, pendingRequestId?}`. `blockedMe` is deliberately absent so a caller cannot enumerate blocks against them. The batch response returns one entry per distinct nonempty account ID in request order (max 100).        |

### Error mapping and problem body

Errors are Problem Details (`application/problem+json`) with `title`, `status`, `detail` and `correlationId` extension (the HTTP trace identifier); blocked/generic cases do not reveal whether a block is the reason.

- 400: self-targeting, invalid/empty IDs, malformed input.
- 401: missing/invalid user identity, missing account version claim, or ineligible/stale caller.
- 403: blocked interaction in either direction (same generic response regardless of who blocked).
- 404: missing/foreign request, missing relationship target, or target account not Active+confirmed for a request (missing/ineligible targets look identical).
- 409: duplicate friendship, request already terminal/conflicting.
- 503: Identity eligibility authority unavailable; operations fail closed without state changes.

## Identity integration

Social graph adds its own client-credentials client (`ourspace-social-graph-service`, scope `ourspace.account-eligibility`, audience `ourspace.identity`) with a distinct secret. The browser client may request `ourspace.social-graph` so its user tokens can reach this API; browser/service credentials remain separated.

Identity exposes `GET /internal/v1/accounts/{accountId}/status` to this service client in addition to the version-checked eligibility route. The status route returns only account ID, status, version and derived Active+confirmed eligibility. The caller path uses version-checked eligibility and the target path uses this status check. No personal data or credentials are returned.

## Events and broker

Each command writes its outbox row with domain state in the same transaction, so an outbox insert failure rolls back the relationship change. Event types (schema version 1, producer `social-graph`):

- `social-graph.friend-request-created.v1` (`aggregateVersion` 1)
- `social-graph.friend-request-declined.v1` / `social-graph.friend-request-cancelled.v1` (request version 2)
- `social-graph.friendship-established.v1` (friendship version 1)
- `social-graph.friendship-removed.v1` (friendship version 2)
- `social-graph.user-blocked.v1` (block version 1)
- `social-graph.user-unblocked.v1` (block version 2)

Envelope JSON (UTF-8, camelCase) fields: `eventId`, `eventType`, `schemaVersion` (1), `producer` (`social-graph`), `aggregateId`, `aggregateVersion`, `occurredAt`, `correlationId` (current activity trace ID or generated N), `causationId` (currently null) and `payload` (object).

| Event type                                 | Aggregate ID / version | Payload fields                                                                                 |
| ------------------------------------------ | ---------------------- | ---------------------------------------------------------------------------------------------- |
| `social-graph.friend-request-created.v1`   | request ID / 1         | `requestId`, `requesterId`, `addresseeId`                                                      |
| `social-graph.friend-request-declined.v1`  | request ID / 2         | `requestId`, `requesterId`, `addresseeId`                                                      |
| `social-graph.friend-request-cancelled.v1` | request ID / 2         | `requestId`, `requesterId`, `addresseeId`, optional `reason: "blocked"` when caused by a block |
| `social-graph.friendship-established.v1`   | friendship ID / 1      | `friendshipId`, `requesterId`, `addresseeId`, `requestId`, `acceptedBy`                        |
| `social-graph.friendship-removed.v1`       | friendship ID / 2      | `friendshipId`, `userId`, `friendId`                                                           |
| `social-graph.user-blocked.v1`             | block ID / 1           | `blockId`, `blockerId`, `blockedId`                                                            |
| `social-graph.user-unblocked.v1`           | block ID / 2           | `blockId`, `blockerId`, `blockedId`                                                            |

Publisher/broker behavior: the outbox dispatcher (`Outbox:PollIntervalMilliseconds` default 1000, `Outbox:BatchSize` default 50) selects pending rows ordered by `OccurredAt, EventId`, publishes persistent messages with publisher confirms to durable topic exchange `ourspace.social-graph` using the event type as routing key, and marks rows processed only after confirmation. AMQP properties include `message_id=eventId`, `correlation_id`, `type=eventType`, `app_id=social-graph`, `content_type=application/json`. Failures increment attempts, keep the row pending with `LastError` (≤2000 chars) and stop that batch for the next poll. Publishing is non-mandatory at exchange level because no queues are bound yet; once consumers bind, unroutable messages are not returned to the publisher. There is no replay CLI or outbox pruning/retention implemented yet, and no downstream queue consumer exists; later feed/messaging services add durable queues, inbox deduplication and version cursors.

## BFF and trusted UI

The BFF relays every public graph route under `/bff` with session authentication, live eligibility enforcement and CSRF protection on non-GET requests, using the fixed upstream table:

| BFF route                                                    | Upstream                                 |
| ------------------------------------------------------------ | ---------------------------------------- |
| `GET /bff/social-graph/friend-requests/incoming`             | incoming list                            |
| `GET /bff/social-graph/friend-requests/outgoing`             | outgoing list                            |
| `POST /bff/social-graph/friend-requests`                     | send request (bounded JSON ≤2 KiB)       |
| `POST /bff/social-graph/friend-requests/{requestId}/accept`  | accept                                   |
| `POST /bff/social-graph/friend-requests/{requestId}/decline` | decline                                  |
| `POST /bff/social-graph/friend-requests/{requestId}/cancel`  | cancel                                   |
| `GET /bff/social-graph/friends`                              | friends list                             |
| `DELETE /bff/social-graph/friends/{friendId}`                | remove friendship (204)                  |
| `GET /bff/social-graph/blocks`                               | blocks list                              |
| `POST /bff/social-graph/blocks/{blockedId}`                  | block                                    |
| `DELETE /bff/social-graph/blocks/{blockedId}`                | unblock (204)                            |
| `GET /bff/social-graph/relationships/{otherId}`              | relationship flags                       |
| `POST /bff/social-graph/relationships/batch`                 | batch relationship flags (<=16 KiB JSON) |

The trusted `/friends` page (see [FRONTEND.md](FRONTEND.md)), linked from the account drawer, searches authenticated active profiles by display name or `@username` via Profiles directory routes (`/bff/profiles/search?q=`, `/bff/profiles/summaries`), enriches every relationship list with display name/`@handle`/avatar when available, and exposes relation-aware send/accept/decline/cancel/remove/block/unblock actions. Removing a friend and blocking require inline confirmation; blocked accounts show only Unblock. Search results exclude the caller and Suspended/DeletionRequested profiles from the local status projection; active profiles are searchable whether or not their page is published, while anonymous public profile delivery still requires approved publication. Live Identity checks remain authoritative when the action is submitted. Accounts without a profile row are not searchable but remain manageable by ID state if already in a relationship list. Generated profile artifacts never receive social tokens or these APIs directly.

## Deployment, backup and tests

Local deployment adds `social-graph-db` (loopback port 15435), the `social-graph` service and gateway host `social-graph.localhost`, its own runtime database role `ourspace_social_graph_app`, generated client/broker secrets, and a least-privilege RabbitMQ publisher user that may write only `ourspace.social-graph`. Migration job provisioning applies its migrations and declares the exchange. Local backup format version 3 includes all four database dumps, key rings, secrets, and RabbitMQ state; `local:verify-backup` restores and queries each dump in scratch databases.

Tests cover domain transitions, private participant-only access, decline/cancel authorization, reverse auto-accept, friendship removal, block/unblock and pending cancellation, blocked interaction denial, target status/outage fail-closed behavior, transactional rollback, concurrent reverse-request and block races, relationship batch shape/validation, real Identity service credentials and status lookup, and real RabbitMQ retry/confirmed envelope publication. Profiles directory tests cover authenticated search ranking/case-insensitivity/wildcard escaping/self and inactive exclusion plus bounded minimal summaries. The Docker browser scenario searches by `@handle` and display name, adds/cancels a request, blocks with confirmation/unblocks, verifies list enrichment and checks outbox processing and the social-graph exchange.

## Configuration and operational notes

Service settings/defaults are listed in [CONFIGURATION.md](CONFIGURATION.md): `ConnectionStrings:SocialGraph`, `Authentication:*`, `Eligibility:*`, `Broker:*` (connection/TLS/`Exchange` default `ourspace.social-graph`) and `Outbox:*`. Health probes are `/health/live` and `/health/ready`. The service uses JWT bearer validation (HTTPS metadata, issuer/audience/lifetime/signature, 30s clock skew) and `StableUser` (GUID `sub`).

Current behavior on account changes: suspended/deletion-requested accounts fail live caller checks and cannot receive new requests (target status check requires Active+confirmed); existing graph rows are retained until the account-erasure/retention policy is decided. No background cleanup or event-based removal of graph data on suspension/deletion is implemented.

## Remaining work and known limits

- Relationship lists/search now use Profiles directory enrichment; future work can add linked public profile routes/actions on result rows once public profile integration is decided.
- Add list pagination/limits and per-route rate-limit/idempotency policy; current list endpoints return all caller rows and search is capped at 10 results (50 candidates) with no general `Idempotency-Key` handling.
- Add outbox replay/pruning/monitoring and machine-readable event/API contract fixtures when downstream services consume the exchange.
- Add feed/messaging consumer queues and inbox processing when those services exist.
- Extend the combined relationship/block authorization contract for messaging/realtime consistency before implementing messaging.
- Define account-suspension/deletion handling for graph rows (retain/anonymize/erase) under the pending erasure, retention and cancellation policy; this increment does not claim permanent erasure.
