# Content service (posts, audiences and media)

Status: product and architecture baseline approved by the product owner on 2026-12-28; implementation is staged as
C0–C4 below. C0 (social-graph relationship/block authorization contract, machine-readable social-graph event
fixtures and outbox replay/pruning), C1 (content service core: text posts with audiences, idempotent creation,
edit/delete, pagination, internal authorization/summaries, outbox/events, BFF relay, trusted `/posts` UI and local
deployment wiring) and C2 (bounded image/audio/video media pipeline: upload/processing jobs, `media` worker mode
with sharp + ffmpeg/ffprobe, normalized outputs, post attachments, content-origin delivery, GC and deletion/hiding)
are implemented 2026-12-28. Reports/moderation (C3) remain next.

Related: [social platform architecture](SOCIAL_PLATFORM_ARCHITECTURE.md), [social graph](SOCIAL_GRAPH.md),
[ADR-020](ARCHITECTURE_DECISIONS.md#adr-020-content-service-post-audiences-media-and-reports),
[MVP specification](MVP_SPECIFICATION.md).

## Approved product decisions

| ID  | Decision                                                                                                                                                                                                                                                                                                 |
| --- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| D1  | Posts have three audiences: `public` (any active, confirmed signed-in account), `friends` (accepted friendship with no block in either direction) and `private` (author only). Anonymous post access is not part of the baseline. A block in either direction denies visibility, including for `public`. |
| D2  | Owners edit a post's title, body and audience in place. Edits bump a monotonic per-post version and `editedAt`, and emit an updated event. There is no edit-history storage or UI in the baseline. Attachments are immutable after creation in the baseline.                                             |
| D3  | A post has an optional title (≤120 characters) and a required plain-text body (≤2,000 characters), plus up to four media attachments (at most one audio and one video; any mix otherwise). Text is rendered as text, never HTML; line breaks are preserved.                                              |
| D4  | Attachments support images, audio and short video through strict per-kind format/size/duration allowlists and mandatory server-side processing/re-encoding (see [Media policy](#media-policy)). Uploaded bytes are never served directly.                                                                |
| D5  | Posts pass deterministic write-time validation. Any eligible viewer can report a visible post; reports feed a moderator queue where a human or AI-assisted second pass reviews them. Removal/restoration is human-decided in the baseline; AI triage is advisory and never an autonomous takedown.       |
| D6  | Under the existing account lifecycle, posts by `Suspended`/`DeletionRequested` accounts are hidden but retained (no permanent erasure yet). Authors can delete their own posts immediately (tombstone + hidden media); this does not claim a completed erasure/retention policy.                         |
| D7  | Owned-post lists and reader lists use opaque cursor pagination ordered by `(createdAt desc, postId desc)` with default 20 and max 50 items. Post creation requires an `Idempotency-Key` header scoped to the caller.                                                                                     |
| D8  | Posts never appear in public profile artifacts. Feed, posts and messaging live in trusted application UI around the isolated profile; social slots remain trusted-app-only until a validated host protocol exists.                                                                                       |

## Service boundary and planned layout

`services/content` is an independently deployable ASP.NET Core service owning its PostgreSQL database
(`ourspace_content` locally, loopback port 15436), migrations, runtime role and transactional outbox. It follows the
same vertical-slice structure as the other services:

- `OurSpace.Content.Domain`: post, media asset/job, report and moderation-case entities and transitions.
- `OurSpace.Content.Application`: use cases for posts, media, moderation/reports, internal authorization and
  account-lifecycle handling; interfaces for stores, Identity, Social Graph, media worker and storage.
- `OurSpace.Content.Infrastructure`: EF Core store/migrations, Identity and Social Graph typed clients, content
  outbox publisher and event codec.
- `OurSpace.Content.Api`: user and BFF-relayed HTTP endpoints, internal service endpoints, worker claim/result
  endpoints, outbox dispatcher, media job scheduling and account-lifecycle consumer.

Planned topology: service host `content-api.localhost:7443` (Caddy routes `/api/*` and `/internal/*` only through
the gateway), media delivery on the existing cookie-free content origin `content.localhost:7443` under
`/post-media/*`, and a dedicated `media` mode in the existing bounded Node worker image (ffmpeg/ffprobe + sharp).
The BFF gains a `ContentService` slice (`Bff:ContentServiceOrigin`) and the trusted frontend gains a `posts` slice;
the existing BFF profile-content slice is unrelated.

Cross-service rules remain unchanged: no shared tables, no cross-service SQL, stable IDs only, live Identity
eligibility checks, fail-closed behavior when Identity or Social Graph is unavailable.

## Authorization rules

Every user operation checks the caller live against Identity (active + confirmed + account version) and denies on
outage (503). Reading/internal authorization also checks the post author's current Identity status. The Post's
`status` is `active`, `deleted` or `removed` (moderation); only `active` posts are visible to readers.

| Situation                                              | Result                                                                          |
| ------------------------------------------------------ | ------------------------------------------------------------------------------- |
| Viewer is the author, post `active`                    | Allowed for every audience, including `private` and `friends`.                  |
| Post `deleted` or `removed`                            | Denied to all readers (404). Author list shows `removed` tombstone; not served. |
| Any block between viewer and author (either direction) | Denied for every audience, including `public`.                                  |
| Audience `private`, viewer is not author               | Denied.                                                                         |
| Audience `friends`, viewer is not author               | Allowed only while an accepted friendship exists with no block either way.      |
| Audience `public`, viewer is not author                | Allowed for active, confirmed, unblocked viewers.                               |
| Non-participant probing another viewer's private data  | 404/403 generic responses; never disclose block direction or existence.         |

Authoritative relationship/block reads use the implemented Social Graph internal contract
`POST /internal/v1/social-graph/authorization/relationships` (service client credentials, scope
`ourspace.social-graph-authorization`, audience `ourspace.social-graph`). Social Graph reads one consistent
repeatable-read snapshot and returns per target `{targetId, isFriend, blockedEitherWay, canInteract}`, where
`canInteract = isFriend && !blockedEitherWay`. Account eligibility is checked separately through Identity.

Consistency point: a block or friendship change committed **before** Content's authorization snapshot is always
enforced. A change committing concurrently after that snapshot can race with an in-flight response; feed reads
therefore re-check live current visibility at serve time, and feed/pagination never rely only on projections.
Messaging's concurrent block/send semantics need a stronger send-time decision and are specified with that service.

## Post and media data model

- `Post`: `id`, `authorId`, `title?`, `body`, `audience`, `status` (`active|deleted|removed`), `version` (starts at
  1; every edit, delete or moderation status change increments it), `createdAt`, `editedAt?`, `deletedAt?`,
  `removedAt?`.
- `PostMedia`: attachment slot (`postId`, `mediaId`, `position`, alt text optional ≤300 chars); cascades with the
  post or media row.
- `MediaAsset`: `id`, `ownerId`, `kind` (`image|audio|video`), `status` (`queued|processing|ready|failed`),
  declared content type, original size/bytes (cleared after processing/failure), output width/height/duration,
  failure reason, attempt count, fencing token/lease, `createdAt`, `updatedAt`, `attachedPostId?`, `purgedAt?`,
  row-version concurrency token.
- `MediaVariants`: immutable normalized outputs per media (`name`, `contentType`, `bytes`, `byteSize`, SHA-256,
  optional width/height/duration), cascade-deleted with the media row.
- `ContentOutboxMessages`: transactional outbox rows for post lifecycle events.
- `ModerationCase` / `PostReport` / moderation audit rows: report aggregation, decisions and append-only audit
  (planned for C3).
- `ContentInboxMessages` + `AccountStatusProjections`: durable lifecycle consumer projections (planned; events
  still never replace live eligibility checks).
- `PostIdempotencyRecords`: caller + key + request digest + stored first response for 24 hours.

Indexes cover author timeline ordering, status filters, media GC (`ready`/unattached/old), report dedupe and
case queue ordering. All writes that change a post's version or status write the outbox event in the same database
transaction. Media completion and post attachment/deletion/outbox commit atomically where they touch the same
aggregate; media cleanup (variants/unattached retention) is handled by the media garbage collector.

## API contract

All user routes are under `/api/v1/content`; routes require a user token for audience `ourspace.content` plus live
eligibility, and are relayed by the BFF under fixed `/bff/posts...` and `/bff/authors/{authorId}/posts` paths. JSON is
camelCase; bounded JSON bodies (16 KiB for post create/edit; internal authorize 32 KiB); unknown request fields are
rejected; timestamps are UTC ISO-8601. Post and media rows below are implemented (C1/C2); moderation rows are planned for C3.

| Method and path                                        | Behavior                                                                                                                                                                                                                                                                                                                                                         |
| ------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `POST /media`                                          | Upload raw bytes with an allowlisted `Content-Type` (bounded per kind: image ≤5 MiB, audio ≤10 MiB, video ≤50 MiB). 202 `{mediaId, kind, status: "queued"}`; enqueues processing. 415 unsupported type, 413 too large, 400 empty.                                                                                                                                |
| `GET /media/{mediaId}`                                 | Owner-only processing status, failure reason and, when ready, output variant metadata (`name`, content type, byte size, dimensions/duration); 404 foreign/missing.                                                                                                                                                                                               |
| `DELETE /media/{mediaId}`                              | Owner deletes an unattached media asset; 204; 409 when attached to a post; 404 foreign/missing.                                                                                                                                                                                                                                                                  |
| `POST /posts`                                          | Requires `Idempotency-Key` (1–128 non-whitespace chars). Body `{title?, body, audience, attachments?: [{mediaId, alt?}]}`; up to 4 attachments, at most one audio/video, each owned, ready and unattached. 201 with post (ETag `"version"`) or replay with `Idempotency-Replayed: true`; reused key with different request returns 409 `IDEMPOTENCY_KEY_REUSED`. |
| `GET /posts/{postId}`                                  | Viewer-authorized post detail with ETag `"version"`; 404 when not visible.                                                                                                                                                                                                                                                                                       |
| `PUT /posts/{postId}`                                  | Owner replaces `{title?, body, audience}` with required `If-Match: "<version>"`; 428 missing, 400 invalid tag, 412 stale, 404 foreign/deleted. Attachments unchanged; unchanged content returns the same version without an event.                                                                                                                               |
| `DELETE /posts/{postId}`                               | Owner deletes; idempotent 204 for own deleted post; 404 missing/foreign; tombstone, version bump, outbox event, media later no longer served.                                                                                                                                                                                                                    |
| `GET /me/posts?cursor=&limit=`                         | Owner's active and moderation-removed posts (deleted excluded), cursor paginated (`limit` 1–50, default 20), ordered `(createdAt desc, postId desc)`.                                                                                                                                                                                                            |
| `GET /authors/{authorId}/posts?cursor=&limit=`         | Viewer-visible posts for one author using the live authorization rules; cursor paginated; used by trusted profile/UI surfaces.                                                                                                                                                                                                                                   |
| `POST /posts/{postId}/reports`                         | Visible viewer reports `{reason, note?}`; creates or joins the post's moderation case; 201 first report, 200 duplicate per reporter/post. Reporter stays private.                                                                                                                                                                                                |
| `GET /moderation/cases?cursor=&limit=&status=`         | Admin-only queue (`admin` role claim); pending/open cases with post summary and report counts.                                                                                                                                                                                                                                                                   |
| `GET /moderation/cases/{caseId}`                       | Admin-only case detail: post text, attachment variants, report reasons/notes (not reporter identities unless an explicit audit need is approved).                                                                                                                                                                                                                |
| `POST /moderation/cases/{caseId}/decision`             | Admin-only `{action: dismiss                                                                                                                                                                                                                                                                                                                                     | remove | restore, notes?}`; human decision, append-only audit, version bump and `post-moderated` event. |
| `POST /api/v1/content/internal/...`                    | Service-only contracts described below; not reachable with browser tokens.                                                                                                                                                                                                                                                                                       |
| `GET content.localhost/post-media/{mediaId}/{variant}` | Anonymous immutable processed media bytes (opaque GUID capability URL), correct MIME, `nosniff`, immutable caching, CORP cross-origin, ETag; 404 for purged/deleted/removed/unattached media. Trusted UI also reads it through the same-origin BFF proxy `/bff/post-media/{mediaId}/{variant}`. Moderation rows below are planned for C3.                        |

Internal service contracts (client-credentials tokens, reserved service clients `ourspace-feed-service` and
`ourspace-messaging-service`, scope `ourspace.content-feed`, `sub == client_id`):

- `POST /internal/v1/content/posts/authorize` `{viewerId, postIds}` (≤100 nonempty; duplicates deduplicated preserving
  order) — implemented in C1. Returns `{viewerId, items:[{postId, allowed, post}]}` where `post` is
  `{postId, authorId, title, body, audience, attachments, createdAt, editedAt, version}` for allowed active posts and
  null otherwise. Performs live Identity status checks for viewer/author and the Social Graph authorization call;
  fails closed (503) when a dependency is unavailable. Feed must call this at serve time before returning or
  paginating items. Identity client registration for the reserved feed/messaging service clients is added when those
  services are introduced; browser user tokens and other services receive 403 (anonymous 401).
- `POST /internal/v1/media-jobs/claim`, `POST /internal/v1/media-jobs/{jobId}/heartbeat` `{fencingToken}` and
  `POST /internal/v1/media-jobs/{jobId}/completion` `{fencingToken, succeeded, variants?, reason?}` — implemented in
  C2 for the bounded `media` worker. Tokens use scope `ourspace.content-worker`, audience `ourspace.content`,
  client `ourspace-worker` and non-user subject; browser/user tokens, other scopes and other clients receive 403
  (anonymous 401). Claim returns `{jobId, kind, declaredContentType, fencingToken, leaseExpiresAt,
originalBase64}` with a 300-second lease (maximum 3 attempts, expired leases reclaimable) or 204. Completion
  reports variants (`name`, `contentType`, `base64`, optional width/height/duration); malformed or incomplete
  variants fail the attempt (retry until 3 attempts) and return 400, stale leases return 409. Successful results
  store immutable variants and clear the original bytes.
- `POST /internal/v1/content/moderation-cases/...` (reserved for C3 if a separate AI triage consumer needs
  claim/result).

Error mapping follows platform conventions: 400 validation, 401 unauthenticated/ineligible, 403 forbidden
(admin/blocked interaction where applicable), 404 missing/foreign/hidden, 409 conflict or media not ready, 412 stale
`If-Match`, 413/415 body limits, 422 unprocessable media/policy, 429 rate-limit, 503 authority/dependency outage.
Idempotency replay of `POST /posts` with the same key and request digest returns the original response; a different
payload with the same key returns 409/422 (`IDEMPOTENCY_KEY_REUSED`).

## Media policy

Attachments are untrusted input. Policy is versioned in the service (`media-policy-v1`) and shared by API validation,
worker processing and UI hint text; enforcement is server-side. Limits:

| Kind  | Accepted input                       | Input bounds                                    | Normalized output                                                                       |
| ----- | ------------------------------------ | ----------------------------------------------- | --------------------------------------------------------------------------------------- |
| Image | JPEG, PNG, WebP                      | ≤5 MiB, ≤4096×4096 per side, ≤16 megapixels     | Metadata-free WebP `full` (≤2048 px longest edge) + `thumb` (≤512 px); no animation     |
| Audio | MP3, Ogg Vorbis/Opus, M4A/AAC        | ≤10 MiB, ≤5 minutes                             | Metadata-free MP3 128 kbps (original mono/stereo preserved), output ≤5 MiB              |
| Video | MP4 (H.264/AAC), WebM (VP8/VP9/Opus) | ≤50 MiB, ≤60 seconds, input ≤1920×1080, ≤30 fps | Metadata-free MP4 H.264/AAC, ≤1280×720, ≤30 fps, output ≤25 MiB + WebP poster (≤512 px) |

- Upload API validation checks size and declared `Content-Type` allowlist (plus magic/decoding checks in the worker);
  mismatches are rejected. SVG, GIF, HTML/scripts and any unlisted format are rejected in the baseline
  (animated-GIF support would be a separate capability change).
- Processing runs in the bounded `media` worker mode with no internet and no database access; it claims jobs with
  leases/fencing through Content's internal API, enforces wall-clock/output bounds per attempt (ffmpeg timeout:
  audio 120 s, video 240 s; process bounds in the container), and terminal failures record a bounded reason. The
  worker decodes only allowlisted formats using sharp for images and ffmpeg/ffprobe for audio/video (the worker
  Docker image installs `ffmpeg`; CI installs ffmpeg for audio/video unit tests). Outputs are checked by magic bytes,
  size, dimensions and duration before upload: images produce metadata-free WebP `full`/`thumb`, audio produces
  metadata-free MP3, video produces metadata-free H.264/AAC MP4 (≤1280×720, ≤30 fps) plus a WebP poster.
- Only normalized outputs are stored and served, under opaque IDs; the original upload is cleared from the media
  row once processed or terminally failed. Outputs are immutable and are deleted/no longer served when their
  attached post is deleted, moderation-removed or GC'd (post deletion immediately sets the media `purgedAt` so
  delivery stops; the collector removes purged/old unattached rows and their variants after the retention window,
  default 24 hours; active attached media is retained).
- Limit changes follow the [capability-change process](IMPLEMENTATION_ROADMAP.md#process-for-changing-a-capability):
  update the versioned policy module, validators, worker, UI hints, fixtures and docs together.

## Moderation and reports

1. **Write-time checks (deterministic):** schema/length limits, plain-text normalization (no HTML execution),
   media-policy validation and processing outcomes, per-account rate limits/idempotency. Failures block the action.
2. **Reporting:** an eligible viewer who can currently see a post may report it with a category
   (`spam`, `harassment`, `hate`, `sexual`, `violence`, `self-harm`, `impersonation`, `other`) and optional note
   (≤500 chars). One open report per reporter/post deduplicates; reports aggregate into one `ModerationCase` per post.
3. **Triage:** reported cases enter `open`. When configured, an AI second pass over the post text may attach an
   advisory assessment (category scores + notes) using the existing provider-neutral boundary; it never sees private
   messages, never inspects media pixels/audio/video, and cannot remove content by itself. Media-bearing reports and
   low-confidence/AI-error cases remain human-only.
4. **Human decision:** an `admin` reviews the case and chooses `dismiss` (case closed, no post change), `remove` (post
   `status=removed`, hidden everywhere, media no longer served, event emitted) or `restore` on a removed post. Every
   decision writes an append-only audit row with actor, time, reason/notes and correlation ID.
5. **Author notification/appeal:** an author-facing removed status is visible in `/me/posts`; a formal appeal flow
   (analogous to profile moderation) is a later C3 decision unless added during implementation.

## Integration events

Producer `content`, durable topic exchange `ourspace.content`, schema version 1, same envelope fields as the other
services (`eventId`, `eventType`, `schemaVersion`, `producer`, `aggregateId`, `aggregateVersion`, `occurredAt`,
`correlationId`, `causationId`, `payload`). Event bodies never include post body text, media bytes or reporter data;
consumers hydrate through the authorized internal content contract.

| Event type                  | Aggregate / version    | Payload fields                                                          |
| --------------------------- | ---------------------- | ----------------------------------------------------------------------- |
| `content.post-created.v1`   | `postId` / 1           | `postId`, `authorId`, `audience`                                        |
| `content.post-updated.v1`   | `postId` / new version | `postId`, `authorId`, `audience` (emitted for any edit/audience change) |
| `content.post-deleted.v1`   | `postId` / new version | `postId`, `authorId`                                                    |
| `content.post-moderated.v1` | `postId` / new version | `postId`, `authorId`, `action` (`removed` or `restored`)                |

`aggregateVersion` equals the post's `version` after the transaction. Consumers must dedupe by `eventId`, ignore
stale/equal aggregate versions and re-check live visibility before serving. Machine-readable fixtures for the three
implemented C1 event types live under `contracts/content/events/` (catalog, envelope and payload schemas) and are
checked by `ContentEventContractTests`; `content.post-moderated.v1` is reserved for C3 and its fixture is added with
that implementation. Content outbox publishing uses confirmed RabbitMQ publishing to `ourspace.content`, plus
`--replay-outbox`, processed-row pruning (`Outbox:ProcessedRetentionDays` default 30, `Outbox:PruneIntervalMinutes`
default 60) and pending backlog logging, mirroring Social Graph. No downstream consumer exists yet.

## Account lifecycle

Every user and internal authorization path performs live Identity checks and fails closed; while an author is
`Suspended` or `DeletionRequested`, their posts are hidden (C1 implements this for post detail, author lists and
internal authorization: suspended/deletion-requested authors return no content/empty lists; rows are retained).
The planned consumption of Identity's account lifecycle queue (`ourspace.content.account-lifecycle`) into an inbox
and `AccountStatusProjections` for lifecycle-aware UI/ordering hints is not implemented in C1 and is deferred to the
media/moderation phases; it will never replace live authorization checks. Media/post author deletion, anonymization
and tombstones will be wired into the permanent erasure/retention decision; the baseline only implements author
delete and later moderation hide.

## Delivery phases and acceptance

- **C0 (implemented 2026-12-28):** Social Graph `POST /internal/v1/social-graph/authorization/relationships` for

  reserved service clients, social-graph event contract fixtures + contract test, outbox replay CLI (`--replay-outbox`)
  and processed-row retention pruning/backlog logging. Content design + ADR-020 recorded.

- **C1 (implemented 2026-12-28) – content service core:** `services/content` Domain/Application/Infrastructure/Api
  projects with own PostgreSQL DB/migrations/runtime role, Identity client `ourspace-content-service` (eligibility +
  Social Graph authorization scopes), real Social Graph authorization HTTP client, text posts CRUD/edit/delete with
  `public`/`friends`/`private` audiences, live Identity/block/friendship enforcement, idempotent `POST /posts` (24h
  response replay + `Idempotency-Replayed`), `If-Match` versioned edits, deletes, cursor pagination, internal
  `posts/authorize`, transactional outbox/events/replay/pruning, `contracts/content/events/` fixtures + contract
  test, Identity client registration/validation and deployment (DB port 15436, `content-api.localhost` host, broker
  publisher/exchange `ourspace.content`, backup format v4), BFF `Posts` relay slice, trusted `/posts` UI with create/
  edit/delete/audience/pagination, and minimal list/author endpoints. Nonempty attachments are rejected with 400 until
  C2; media/moderation tables and lifecycle projection consumer are planned for their phases. Acceptance tests cover
  create/replay/key-reuse, edit If-Match, delete/tombstone isolation, audience/friendship/block/inactive-author and
  outage visibility, cursor pagination, internal authorization policy/validation/outages, migrations, event contract
  schemas and real Identity-to-Social-Graph service-token calls.
- **C2 (implemented 2026-12-28) — media pipeline:** `MediaAsset`/`MediaVariant`/`PostMedia` schema + migration,
  upload/status/delete endpoints and worker claim/heartbeat/completion protocol with `ourspace.content-worker`
  scope and 300 s leases/fencing, bounded `media` worker mode (sharp + ffmpeg/ffprobe), normalized WebP/MP3/MP4 +
  poster variants, attachment handling in post creation/responses/authorization, content-origin `/post-media/*`
  delivery and BFF same-origin media proxy, `/posts` upload/progress/preview/alt/remove UI, immediate media purge
  on post delete, retention GC hosted service, Caddy/compose `media` worker and worker image `ffmpeg` install.
  Acceptance tests cover image/audio/video processing (audio/video skipped locally without ffmpeg; run in CI with
  ffmpeg), magic/metadata/limit rejection, worker policy/lease/retry validation, kind/ownership/attachment limits,
  delivery headers and delete/unpurged GC behavior; backend integration + domain tests pass.
- **C3 — reports/moderation:** reports/cases/admin queue/AI advisory triage/remove/restore/audit + UI. Acceptance:
  reporting authorization, duplicate report aggregation, admin-only decisions, stale cases, removal visibility/event
  checks, audit rows, outage/fail-closed behavior.
- **C4 — feed and messaging (separate services):** after C1–C3, implement Feed with durable content/graph/profile
  consumers, inbox/dedupe/rebuild and authoritative visibility checks; then Messaging with a defined concurrent
  block/send consistency rule, persisted history, deduplicated sends and authenticated real-time delivery/reconnect.

## Open decisions still required before their phase

- Feed: ordering/cursor contract, projection rebuild/checkpoint procedure, retention of feed inbox/projection, and
  whether to expose a viewer-facing "public" discovery surface (anonymous access remains out of scope).
- Messaging: message size/rate limits, attachment support (whether it reuses Content media policy), retention/deletion,
  and the stronger combined relationship/block send-time consistency rule with concurrent block/send.
- Moderation: category-specific thresholds for AI advisory, author appeal flow, whether AI may ever auto-hide
  high-confidence deterministic classes, and media moderation beyond human review.
- Operations: concrete latency/availability targets, per-route rate limits, object storage/CDN for media at scale,
  telemetry dashboards/alerts.
- Permanent account erasure/retention policy shared across Profiles, Identity, Social Graph and Content.
