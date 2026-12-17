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

DTO/field names follow ASP.NET camelCase JSON. Error mapping:

- 400: self-targeting or invalid input.
- 401: missing/invalid user identity, missing account version, or ineligible caller.
- 403: blocked interaction in either direction.
- 404: missing/foreign request, missing relationship target, or target account not Active+confirmed for a request.
- 409: duplicate friendship or request already in a terminal/conflicting state.
- 503: Identity eligibility authority unavailable; operations fail closed.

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

The envelope carries event ID, type, schema version, producer, aggregate ID/version, UTC occurrence time, correlation ID, optional causation ID and minimal ID-only payload. The outbox dispatcher publishes persistent messages with publisher confirms to the durable topic exchange `ourspace.social-graph`, using the event type as routing key, and marks rows processed only after confirmation. A failed publish leaves the row pending with attempt/error metadata for the next poll. No downstream queue consumer exists yet; later feed/messaging services add their own durable queues, inbox deduplication and version cursors.

## BFF and trusted UI

The BFF relays the routes under `/bff/social-graph/...` with session authentication, live eligibility enforcement and CSRF protection on mutations. The trusted `/friends` page, linked from the account drawer, lists incoming/outgoing requests, friends and blocks and exposes send/accept/decline/cancel/remove/block/unblock actions. It uses account IDs until a later trusted profile-lookup/name enrichment contract exists. Generated profile artifacts never receive social tokens or these APIs directly.

## Deployment, backup and tests

Local deployment adds `social-graph-db` (loopback port 15435), the `social-graph` service and gateway host `social-graph.localhost`, its own runtime database role `ourspace_social_graph_app`, generated client/broker secrets, and a least-privilege RabbitMQ publisher user that may write only `ourspace.social-graph`. Migration job provisioning applies its migrations and declares the exchange. Local backup format version 3 includes all four database dumps, key rings, secrets, and RabbitMQ state; `local:verify-backup` restores and queries each dump in scratch databases.

Tests cover domain transitions, private participant-only access, decline/cancel authorization, reverse auto-accept, friendship removal, block/unblock and pending cancellation, blocked interaction denial, target status/outage fail-closed behavior, transactional rollback, concurrent reverse-request and block races, real Identity service credentials and status lookup, and real RabbitMQ retry/confirmed envelope publication. The Docker browser scenario uses `/friends` through the BFF and verifies eligibility-backed writes, outbox processing and the social-graph exchange.

## Remaining work

- Enrich relationship lists with trusted display/profile metadata and a profile-to-account lookup path.
- Add feed/messaging consumer queues and inbox processing when those services exist.
- Extend the combined relationship/block authorization contract for messaging/realtime consistency before implementing messaging.
- Permanent erasure, retention and cancellation policy for deletion-requested accounts remains pending; this increment does not claim permanent erasure.
