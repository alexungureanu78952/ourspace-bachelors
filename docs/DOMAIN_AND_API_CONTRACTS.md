# Domain and API contracts

Status: current implementation contract, updated 2026-12-17. Paths are relative to `/api/v1` unless noted. This document is the human-readable contract; no generated OpenAPI file is published yet, and machine-readable runtime schemas exist only for the profile document/runtime under `runtime/contracts/schemas/`. The trust boundary is the BFF/API authorization described below, not this document.

## Platform service context

The profile subsystem below belongs to `services/profiles`. Identity owns accounts/status and service credentials; `services/social-graph` owns friends/requests/blocks; the BFF owns browser sessions and relays fixed routes. See [SOCIAL_PLATFORM_ARCHITECTURE.md](SOCIAL_PLATFORM_ARCHITECTURE.md), [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md), [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md), and [AUTHENTICATION.md](AUTHENTICATION.md). Each service has its own PostgreSQL database; cross-service references are stable IDs only.

## Current profile records

| Record                         | Current ownership and invariants                                                                                                                                                                                                                                                                                                                                 |
| ------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Profile                        | `id`, `ownerId`, `displayName`, `handle`, `bio`, `createdAt`, `content` (`profile-data-v2` JSON, legacy rows upgrade on read), `contentVersion`, internal `isArchived`. At most one active profile per owner, enforced by a filtered unique index. Handle is 3–30 lowercase alphanumerics/hyphens, unique, reserved words refused; renames retain aliases.       |
| ProfileContent                 | `profile-data-v2`: `schemaVersion`, `displayName`, `tagline`, `mood`, `bio`, `sections[]` (≤20), `lists[]` (≤10, items ≤30), `facts[]` (≤5, items ≤20), `links[]` (≤20), `avatar` (or null). See [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md).                                                                                                           |
| Revision                       | `id`, `profileId`, `parentRevisionId?`, `origin` (manual/ai/repair), `sourceDigest`, `createdBy`, `createdAt`, immutable source bundle v1 or v2. A parent must belong to the same profile; repair requires a parent; database trigger rejects updates.                                                                                                           |
| BuildJob                       | `id`, `profileId`, `revisionId`, `status`, attempts (default max 3), lease/fencing token, cancellation flag, `dataSnapshot`, `contentVersion`, diagnostics, `replayArtifactId?` for cold-artifact re-render. Claims use `FOR UPDATE SKIP LOCKED`; worker submissions are fenced/idempotent for the same attempt.                                                 |
| ProfileArtifact                | Immutable rendered output with HTML bytes, headers, metadata, source/build provenance, `contentVersion`, optional `purgedAt`. Publishing/rollback selects an existing artifact; invalid source never becomes a successful artifact. Cold artifacts retain their recipe (source revision + data snapshot) and can be re-rendered into the same artifact identity. |
| Publication                    | `profileId`, `artifactId?`, monotonically increasing `version`, `updatedAt`, `updatedBy`; every publish/unpublish/rollback writes an append-only `PublicationAudit` in the same transaction.                                                                                                                                                                     |
| PublicationValidation          | Immutable accepted validation report per artifact/publish action, including findings, accepted warnings and moderation review link.                                                                                                                                                                                                                              |
| ModerationReview               | One per artifact: `pending_ai` → `pending_human` or `approved`/`rejected`, with AI/provider metadata, human decision notes, appeal state; avatar-bearing pages cannot be approved solely by AI and require human review.                                                                                                                                         |
| ArtifactRevocation             | Append-only admin revocation reason for an artifact; revoked artifacts are not publicly delivered, cannot be validated/published/restored, and remain audit history.                                                                                                                                                                                             |
| AvatarJob / ProfileAsset       | Upload job (1 byte–5 MiB) processed by the bounded assets worker into a metadata-free 512×512 WebP (max output 2 MiB, ≤16M input pixels, JPEG/PNG/WebP still images). Successful output is an immutable `ProfileAsset` addressed by GUID and served anonymously from the content origin; unreferenced assets are garbage-collected.                              |
| GenerationRun / GenerationStep | Bounded AI run: status `queued`/`generating`/`building`/`succeeded`/`failed`/`exhausted`/`cancelled`; up to configured model calls/tokens; each step records provider/model/prompt version/token usage/latency/diagnostics; candidates become immutable revisions and ordinary builds.                                                                           |
| Account projections/inboxes    | Profiles and BFF each own an inbox keyed by lifecycle `eventId` and an `AccountStatusProjection` keyed by `accountId`/latest version. They are projections, not authoritative account state.                                                                                                                                                                     |

## Source bundles and profile documents

- `profile-source-v1` / `profile-runtime-v1`: legacy constrained JSX `Profile.tsx` + `styles.css`; see [RUNTIME_V1_CONTRACT.md](RUNTIME_V1_CONTRACT.md).
- `profile-source-v2`: `profile.json` document bundle (`authoring: document`) or ejected code (`Profile.tsx` + `styles.css`, `authoring: code`). Document schema, compiler, policy v2, links/avatar rules and artifact v2 are in [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md).
- Generated profile artifacts are untrusted data rendered under restrictive CSP in a sandboxed iframe without same-origin permission; they never receive application tokens or direct social/API access.

## Job and workflow state

- Build: `queued → running → succeeded | failed | rejected | cancelled`. Only transient `failed` outcomes retry (up to max attempts); invalid/rejected source is terminal; lease expiry requeues while attempts remain; stale fencing tokens cannot commit; cancellation wins over results. A successful build stores exactly one artifact.
- Cold artifact re-render: a replay build job uses the saved source revision + content snapshot and materializes the existing artifact identity (`PurgedAt` cleared on hydration) without creating a new history entry. Re-rendered artifacts must match the saved recipe/source digest.
- Generation: `queued → generating → building → succeeded | failed | exhausted | cancelled`; a worker holds one model-call lease at a time and reports candidate/invalid_output/provider_error; budget exhaustion is terminal; one active run per profile and a per-owner daily limit return 429.
- Moderation: publishing creates a `pending_ai` review; AI approval is authoritative unless an avatar requires human review; AI failures retry and then move to `pending_human`; rejection can be appealed once to `pending_human`; only admin accounts decide human reviews/revocations.
- Avatars: upload creates an `AvatarJob` (`queued`), the assets worker claims/heartbeats/completes it with fencing, and successful assets are stored; failure retains a bounded reason. Jobs are owner-scoped.
- Retention: background retention purges old published HTML bytes, deletes never-published artifacts and trims old audit rows according to `Retention:*`; see [BACKEND_FOUNDATION.md](BACKEND_FOUNDATION.md#artifact-retention-and-cold-restore).

## Creator-facing Profiles API

All private routes require a valid user token with audience `ourspace.profiles` and a live eligibility check/account version. Ownership failures return 404 without revealing existence.

| Method and path                                                | Behavior                                                                                                                                                                       |
| -------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `POST /profiles`                                               | Create the caller's single active profile (`displayName`, optional `bio`/`handle`); 201 + Location; duplicate 409.                                                             |
| `GET /profiles/me`                                             | Caller's active profile or 404.                                                                                                                                                |
| `PUT /profiles/me`                                             | Update display name/bio/optional handle on the caller's profile.                                                                                                               |
| `PUT /profiles/me/handle`                                      | Change handle with alias retention/claim rules.                                                                                                                                |
| `GET /profiles/{profileId}`                                    | Owned profile metadata.                                                                                                                                                        |
| `GET /profiles/{profileId}/content`                            | `{version, content}` plus strong ETag.                                                                                                                                         |
| `PUT /profiles/{profileId}/content`                            | Replace `profile-data-v2`; requires `If-Match: "<version>"` (428 missing, 412 stale, 409 race); increments version.                                                            |
| `POST /profiles/{profileId}/revisions`                         | Append immutable manual revision (source v1 or v2); 201; max body 128 KiB.                                                                                                     |
| `GET /profiles/{profileId}/revisions`                          | Newest-first metadata with opaque cursor + limit (default 20, max 50).                                                                                                         |
| `GET /profiles/{profileId}/revisions/{revisionId}`             | Owned revision with source bundle.                                                                                                                                             |
| `POST /profiles/{profileId}/revisions/{revisionId}/build-jobs` | Schedule build; 202.                                                                                                                                                           |
| `GET /build-jobs/{jobId}`                                      | Owned job status/attempts/diagnostics.                                                                                                                                         |
| `POST /build-jobs/{jobId}/cancellation`                        | Request cancellation; idempotent.                                                                                                                                              |
| `GET /profiles/{profileId}/page`                               | Latest successful artifact as a fresh short-lived content-origin preview URL.                                                                                                  |
| `POST /artifacts/{artifactId}/preview-sessions`                | Issue preview session (201), or 202 render job for a cold/purged artifact.                                                                                                     |
| `POST /profiles/{profileId}/generation-runs`                   | Start generation `{prompt, baseRevisionId?, mode?, templateId?}`; 202/429; modes `document                                                                                     | plan | theme | ranked | repair`. |
| `GET /generation-runs/{runId}`                                 | Owned run status/steps/diagnostics/alternatives.                                                                                                                               |
| `POST /generation-runs/{runId}/cancellation`                   | Cancel run (idempotent).                                                                                                                                                       |
| `GET /profiles/{profileId}/publication`                        | Current publication pointer and moderation summary, with ETag.                                                                                                                 |
| `GET /profiles/{profileId}/publication/history`                | Publication audit entries with artifact/revision metadata and purged state.                                                                                                    |
| `GET /profiles/{profileId}/publication/validation?artifactId=` | Pre-publication validation report (content, layout references, artifact/policy/revocation/moderation checks).                                                                  |
| `PUT /profiles/{profileId}/publication`                        | Publish/unpublish `{artifactId?, acceptWarnings, acceptModeration}` with `If-Match`; validation errors block (422 with `code` and report), moderation consent required.        |
| `POST /profiles/{profileId}/publication/restore`               | Restore a previously published artifact with `If-Match` and `{artifactId}`; immediate 200 or 202 render job for cold artifact; rejected if never published/revoked/unapproved. |
| `GET /moderation/access`                                       | `{moderator}` for the caller.                                                                                                                                                  |
| `GET /moderation/reviews`                                      | Admin-only pending-human review summaries.                                                                                                                                     |
| `GET /moderation/reviews/{reviewId}`                           | Admin-only review detail/content/handle.                                                                                                                                       |
| `POST /moderation/reviews/{reviewId}/appeal`                   | Owner appeal of AI rejection with notes; moves review to `pending_human`.                                                                                                      |
| `POST /moderation/reviews/{reviewId}/decision`                 | Admin decision `{approve, notes?}`.                                                                                                                                            |
| `POST /artifacts/{artifactId}/revocation`                      | Admin-only append revocation `{reason}`.                                                                                                                                       |
| `POST /profiles/{profileId}/avatar`                            | Upload bounded image bytes (≤5 MiB); 202 avatar job.                                                                                                                           |
| `GET /profiles/{profileId}/avatar-jobs/{jobId}`                | Owner avatar job status.                                                                                                                                                       |
| `POST /assets/garbage-collection`                              | Admin-only immediate asset garbage-collection using configured retention.                                                                                                      |

Public/anonymous routes (not under `/api/v1` except metadata) and content-origin routes:

- `GET /api/v1/public/profiles/{handle}`: anonymous metadata for approved published profiles (`profileId`, current `handle`, `displayName`, optional `avatarAssetId`, content-origin `pageUrl`); aliases resolve to the current handle; missing/unapproved/hidden/revoked accounts return 404.
- `GET /public/profiles/{profileId}`: content-origin published artifact HTML/CSP headers; no cookies; 404 if not approved/published/revoked/hidden/purged.
- `GET /preview/{token}`: anonymous short-lived preview capability; 10-minute expiry, hashed token at rest; no credentials; 404 when invalid/expired.
- `GET /assets/{assetId}`: anonymous immutable avatar bytes (`Cache-Control: immutable`, nosniff, cross-origin resource policy) on the content origin.

## Internal worker API (Profiles)

Worker endpoints require client-credentials token with scope `ourspace.worker`, client ID `Authentication:WorkerClientId` (default `ourspace-worker`), and non-GUID subject. All bodies are bounded JSON (`415` without JSON content type, `413` over limits, `400` malformed).

| Group       | Endpoints                                                                                                                                                                                    |
| ----------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Build jobs  | `POST /internal/v1/build-jobs/claim` `{workerId}`; `POST /{jobId}/heartbeat` `{fencingToken}`; `POST /{jobId}/completion` `{fencingToken, outcome, transient, diagnostics?, artifact?}`      |
| Generation  | `POST /internal/v1/generation-runs/claim`; `POST /{runId}/heartbeat` `{fencingToken}`; `POST /{runId}/steps` `{fencingToken, outcome: candidate                                              | invalid_output | provider_error, transient, provider, model, promptVersion, inputTokens, outputTokens, latencyMs, diagnostics?, authoring?, files?, alternatives?}` |
| Moderation  | `POST /internal/v1/moderation-reviews/claim`; `POST /{reviewId}/heartbeat` `{fencingToken}`; `POST /{reviewId}/completion` `{fencingToken, approved, provider, model, categories?, reason?}` |
| Avatar jobs | `POST /internal/v1/avatar-jobs/claim`; `POST /{jobId}/heartbeat` `{fencingToken}`; `POST /{jobId}/completion` `{fencingToken, succeeded, webpBase64?, width?, height?, sha256?, reason?}`    |

Claims return 200 with a claim or 204 when idle. Stale/foreign fencing tokens return 409; malformed results return 400 without changing state; duplicate reports for the same attempt/outcome are idempotent where documented.

## Identity internal contracts

- `GET /internal/v1/accounts/{accountId}/eligibility?accountVersion=N`: requires one of the service clients (`ourspace-profiles-service`, `ourspace-bff-service`, `ourspace-social-graph-service`) with scope `ourspace.account-eligibility` and audience `ourspace.identity`; returns `{accountId, status, version, eligible}` or 404; missing/invalid `accountVersion` returns 400. `eligible = Active + EmailConfirmed + version == N`.
- `GET /internal/v1/accounts/{accountId}/status`: same service authorization; returns `{accountId, status, version, eligible}` with `eligible = Active + EmailConfirmed` without caller version comparison; used for social-graph target validation.

## BFF route surface

The BFF exposes same-origin `/bff` routes and embeds the static frontend. All private routes enforce the session cookie, live eligibility/account version, and CSRF on non-GET; fixed server-built upstream paths only. Public routes are `GET /bff/login`, `GET /bff/public/profiles/{handle}`, `GET /bff/assets/{assetId}`, and health probes.

- Auth/account: `GET /bff/me`, `GET /bff/csrf`, `POST /bff/logout`, `GET /bff/account/delete?locale=`, `GET /bff/login?returnUrl=`.
- Profiles relay: mirrors creator routes as `/bff/profiles...`, `/bff/build-jobs...`, `/bff/generation-runs...`, `/bff/moderation...`, `/bff/artifacts...`, including `/bff/profiles/{id}/page`, publication, revisions, content, avatar/avatar-jobs, preview-sessions, revocation, moderation decisions/appeals.
- Social graph relay: `/bff/social-graph/friend-requests...`, `/bff/social-graph/friends...`, `/bff/social-graph/blocks...`, `/bff/social-graph/relationships/{otherId}`; exact routes are listed in [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md).
- Static fallback serves `<prefix>.html` (for example `/p`, `/friends`, `/profile`, `/editor`) or `index.html`; see [FRONTEND.md](FRONTEND.md).

## Cross-cutting API behavior

- Actor identity comes from the validated token/session (`sub` GUID); client-supplied owner IDs are ignored. Private Profiles/Social Graph/BFF operations use live Identity eligibility rather than trusting event projections or token age; unavailable authority gives 503, ineligible/stale gives 401 (BFF removes session), missing/foreign resources return 404.
- JSON uses camelCase; unknown request fields are rejected on strict DTOs where `[JsonUnmappedMemberHandling(Disallow)]`/record binding is used. Profile mutations use bounded JSON: content/revision 128 KiB, publication 4 KiB, generation start 16 KiB, generation report 256 KiB, moderation decision/appeal/revocation 8 KiB (4–16 KiB per endpoint), avatar upload 5 MiB.
- Problem responses are `application/problem+json`/validation problems with `title`, `status`, `detail` (where applicable), and `correlationId` trace extension on Profile/Social Graph exception mappings; domain-specific `code` extensions include `REVISION_*`, `GENERATION_*`, `PUBLICATION_*`, `ARTIFACT_REVOKED`, `ANTIFORGERY`/BFF CSRF error, and social-graph mapped statuses.
- Status conventions: 400 validation/malformed, 401 unauthenticated/ineligible, 403 forbidden (moderator or blocked interaction), 404 unknown/foreign/hidden, 409 conflict/concurrent/lease/duplicate, 412 stale If-Match, 413 too large, 415 wrong content type, 422 rejected policy/validation/artifact/generation, 428 missing If-Match, 429 generation limit (and Identity global rate limit), 503 eligibility authority outage.
- `Idempotency-Key` is **not implemented** for general creator POSTs; current safety comes from immutable revisions, unique constraints, ETags/If-Match on content/publication, idempotent cancellations and worker fencing/idempotency. Do not assume a general Idempotency-Key contract yet.
- Rate limiting: Identity has a fixed 100 requests/minute per remote IP limit (queue 0, 429). Profiles generation has model-call/token/per-owner daily limits. General per-route rate limits/idempotency for Profiles and Social Graph remain future work.
- Correlation IDs propagate through trace IDs/outbox events; structured outbox envelopes/headers are defined in [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md) and [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md).
