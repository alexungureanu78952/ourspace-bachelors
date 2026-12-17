# Backend foundation

Status: current implementation reference for the Profiles service, profile workers and delivery pipeline, updated 2026-12-17. See [README.md](README.md) for the documentation map; full endpoint/worker tables are in [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md) and settings/defaults in [CONFIGURATION.md](CONFIGURATION.md).

## Agreed decisions

- .NET 10 services, EF Core and PostgreSQL.
- Dedicated ASP.NET Core Identity service with its own database; profiles owns a separate database.
- Browser authentication uses an HttpOnly session through the dedicated BFF.
- Application operations depend on ICurrentUser, not cookies, tokens or HttpContext.
- Unit tests supply a fake current user; API integration tests register a test-only authentication handler. Real ownership rules stay enabled.
- The user approved OpenIddict and a dedicated ASP.NET Core BFF; public registration, email confirmation and password reset are also approved.

The profiles API validates JWTs issued by the identity service. OpenIddict supplies the protocol server; the separate BFF manages browser cookies and server-side tokens. See [AUTHENTICATION.md](AUTHENTICATION.md) for account flows and configuration.

## What is implemented

Identity contains IdentityUserAccount with stable GUID identifiers, an EF context, migrations and shared identity policy registration. ASP.NET Core Identity handles hashing. The configured baseline requires unique email, a 12-character minimum password and lockout settings. Registration, confirmed-email login, recovery, SMTP delivery, OpenIddict issuance, BFF sessions and account lifecycle are implemented; see [AUTHENTICATION.md](AUTHENTICATION.md) and [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md).

Profiles separates Domain, Application, Infrastructure and API projects. Domain validates names and ownership. Application creates/retrieves profiles through IProfileStore and ICurrentUser. Infrastructure persists through EF Core; API adapts authentication and HTTP.

Core profile rules:

- `POST /api/v1/profiles` creates an owned private profile; 201 and Location. `GET/PUT /api/v1/profiles/me`, handle changes, content, revisions, builds, previews, generation, publication, moderation, avatars and public delivery are listed in [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).
- Anonymous requests receive 401; authenticated principals without a usable nonempty GUID `sub` receive 403. Another owner's profile and an absent profile both return 404. The owner is derived from authentication; a submitted owner ID cannot choose another owner.
- Invalid names/fields receive 400 Problem Details.
- `/health/live` and `/health/ready` are anonymous probes; readiness checks database connectivity, not complete migration/application readiness.

The profiles API rejects missing/insecure issuer configuration at startup. JWT validation requires the configured issuer/audience, a trusted signature, lifetime and HTTPS metadata. A 30-second clock skew is configured. No test header, development bypass or fake authentication switch exists in production code.

Profile creation and a minimal outbox record commit atomically. The record includes event ID/type/schema, producer, aggregate ID/version, correlation ID, optional causation ID and a minimal profile/owner payload. Root commands have no event causation ID yet. This is an internal foundation record, not a public feed signal; profile-event dispatch remains unimplemented. Identity account-lifecycle events now use their own transactional outbox, RabbitMQ dispatcher, durable consumer queues, inboxes/projections and replay support described in [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md).

## Configuration and running

The services read configuration from environment variables or standard .NET configuration providers. Do not commit credentials.

The complete configuration reference, including Profiles retention/avatars/generation/broker settings, Identity/BFF/Social Graph settings and validation ranges, is in [CONFIGURATION.md](CONFIGURATION.md). The main Profiles settings are `ConnectionStrings:Profiles`, `Authentication:Authority`, `Authentication:Audience`, `Authentication:WorkerClientId`, `Eligibility:*`, `Preview:ContentOrigin`, `Broker:*`, `Avatars:*`, `Retention:*` and `Generation:*`.

Use dotnet run --project services/profiles/src/OurSpace.Profiles.Api or the corresponding identity/BFF/social-graph API project after configuration. There is deliberately no working fake-login development endpoint.

The runnable Docker deployment is defined in infra/compose.yml and documented in [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md). It generates ignored credentials, mounts per-service secrets, uses pinned images, runs migrations separately, and starts HTTPS routing and a STARTTLS local mailbox. Database ports bind only loopback. Use npm run local:up; environment-supplied database passwords are no longer required by Compose.

Migrations are explicit, not applied on application startup:

```powershell
dotnet tool restore
dotnet ef database update --project services/profiles/src/OurSpace.Profiles.Infrastructure
dotnet ef database update --project services/identity/src/OurSpace.Identity.Infrastructure
dotnet ef database update --project services/bff/src/OurSpace.Bff.Infrastructure
dotnet ef database update --project services/social-graph/src/OurSpace.SocialGraph.Infrastructure
```

These commands read the corresponding ConnectionStrings__Profiles / ConnectionStrings__Identity / ConnectionStrings__Bff / ConnectionStrings__SocialGraph variable through the design-time factories. Without it, the factories use localhost database/user names without a password; they do not connect during migration generation. Apply migrations only against the intended service-owned database, using an appropriate migration identity. Production migration review/privilege separation remains required.

## Tests and quality

The portable backend gate is npm run check:backend. It requires OURSPACE_TEST_POSTGRES and performs locked restore/dependency auditing, a warning-free analyzer build, formatting verification, unit tests and real PostgreSQL integration tests. No database test is silently skipped.

The test connection must point to a dedicated loopback PostgreSQL instance with Database=ourspace_test_admin and permission to create/drop databases. Tests create only random ourspace_test_<guid> databases, use separate databases for identity/profiles/BFF, apply actual migrations and remove those generated databases afterward. Never supply production credentials.

Windows, with PostgreSQL 18 binaries installed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-backend-local.ps1
```

This script creates a separate password-protected cluster under ignored .local/, chooses a free loopback port, runs the entire backend gate, shuts down the cluster and removes only its verified temporary directory. The command's execution-policy override applies to that invocation. It does not reconfigure the installed PostgreSQL service. It needs Node, the installed PostgreSQL initdb/pg_ctl/createdb tools and a Playwright browser. The Windows default is Edge; elsewhere install Chromium with npx playwright install chromium.

CI uses the same gate with an ephemeral PostgreSQL service. npm run check continues to check the TypeScript runtime; npm run check:all runs both gates and requires the test database environment.

Coverage includes:

- Domain name/identifier boundaries, current-user ownership and anonymous rejection.
- Owner API access, foreign-user denial, persistence through a new API host and rejected owner spoofing.
- Concurrent profile creation yields one success and conflicts for the other requests; the migration preserves historical duplicates, deterministically selects the active profile and hides archived rows from lookup.
- Test authentication confined to the test host; production JWT handling ignores the test header.
- Genuine RSA-signed test tokens accepted by the real JWT validator; wrong audience, expired tokens and untrusted signatures rejected.
- Insecure issuer configuration rejected.
- Actual migrations applied repeatedly and checked against EF models.
- Profile/outbox transaction rollback on failed persistence.
- Real Identity password hashing, password checks, minimum length and duplicate-email rejection using the production identity registration.

Test signing keys and static issuer metadata live in the test assembly only. The additional authentication browser scenario exercises the real self-hosted issuer, account forms, login/logout, cookies, CSRF, token renewal and password reset. Email delivery is captured through a test-only adapter.

Packages and the EF tool are pinned; NuGet lockfiles support --locked-mode. Recommended analyzers and warnings-as-errors apply to handwritten code. EF migration files are marked generated in EditorConfig. Use dotnet format OurSpace.slnx before committing C# changes. Keep the installed SDK/runtime security patches current; global.json currently records the available 10.0.204 SDK with compatible .NET 10 feature-band roll-forward; container SDK/runtime images are pinned by digest.

### Profile revisions

Owned, immutable source revisions (ADR-003) are stored in ProfileRevisions:

- POST /api/v1/profiles/{profileId}/revisions appends a manual revision; 201 and Location. The body is {parentRevisionId?, source}, where source is a profile-source-v1 bundle (manifest plus exactly Profile.tsx and styles.css).
- GET /api/v1/profiles/{profileId}/revisions lists metadata newest first, with an opaque cursor and limit (default 20, maximum 50).
- GET /api/v1/profiles/{profileId}/revisions/{revisionId} returns the revision with its source.
- The BFF relays these under /bff/profiles/{id}/revisions. Mutations require the CSRF token, like other BFF writes.

The service enforces bundle shape only: exact version identifiers, entry point, the per-file and 64 KiB serialized-bundle limits from runtime policy, and well-formed Unicode. Unknown members are 400, missing fields 400 and unsupported bundles 422 with a code. Both the BFF and the API cap request bodies at 128 KiB (413). JSX grammar, CSS and tree policy are not checked here; the runtime worker will do that before any artifact exists, so an accepted revision is not a valid or publishable profile.

sourceDigest is the SHA-256 of the runtime's canonical JSON for the bundle. A unit test pins it against the TypeScript serializer, so it equals the artifact metadata sourceDigest. A parent must belong to the same profile, and a repair revision requires a parent. A database trigger rejects UPDATE on revision rows. DELETE is left available for the future erasure workflow.

All private Profiles operations authorize through ProfileAccess, the insertion point for account eligibility per ADR-013. Not yet implemented for revisions: Idempotency-Key handling, rate limits and audit events.

### Build jobs, artifacts and previews

Builds follow the job state machine in DOMAIN_AND_API_CONTRACTS.md; see ADR-014 for the decisions behind them.

- Creators: `POST /api/v1/profiles/{profileId}/revisions/{revisionId}/build-jobs` schedules a build (202). `GET /api/v1/build-jobs/{jobId}` returns status, attempts and diagnostics. `POST /api/v1/build-jobs/{jobId}/cancellation` is idempotent. `POST /api/v1/artifacts/{artifactId}/preview-sessions` returns a short-lived preview URL on the content origin (201), or 202 with a render job for a cold/purged artifact. `GET /api/v1/profiles/{profileId}/page` returns a fresh preview for the latest imageable build. The BFF relays these under `/bff`.
- Worker (scope ourspace.worker only): POST /internal/v1/build-jobs/claim, /{jobId}/heartbeat and /{jobId}/completion. Claims use FOR UPDATE SKIP LOCKED. Every claim increments the fencing token, and only the current token may heartbeat or complete. Completion is idempotent for the same attempt and outcome. A cancellation requested while running wins over any result.
- Leases: an expired lease makes the job claimable again while attempts remain (3 by default). Otherwise the job settles as failed, or as cancelled when cancellation was requested.
- Preview: GET /preview/{token} is anonymous and answers with the stored artifact bytes and headers. Caddy routes it only from the content origin.

Tests cover the state machine and artifact verification (unit), the full HTTP protocol on PostgreSQL including six concurrent claimants and stale fencing, and real OpenIddict client-credentials tokens validated by Profiles. The deployed stack is also checked end to end by the Docker browser scenario: real SMTP confirmation, login/logout, profile creation, editor/styles build and accessibility, sandboxed iframe previews, social graph, and account lifecycle flows. The preview is served from the content origin with runtime CSP and no cookies; the Profiles origin refuses preview paths; the build worker has no outbound internet access.

### Profile content (profile-data-v2)

See PROFILE_DOCUMENT_SPEC.md section 4. `GET /api/v1/profiles/{profileId}/content` returns `{version, content}`; `PUT` replaces the content and requires `If-Match: "<version>"` (428 without it, 412 on a stale version, 409 on a lost database race). The content is stored as validated JSON in `Profiles.Content` with mirrors of the limits in `ProfileContent`, updates `ContentVersion` optimistically and keeps the legacy display name and bio columns in step so existing pages keep working. A profile created before the document format reads as v2 with empty tagline, mood, lists and facts. The BFF relays both routes; the edit page is the v2 content form. Revisions now accept `profile-source-v2`: a document bundle carries only `profile.json`, an ejected code bundle carries `Profile.tsx` and `styles.css`. A v2 revision is stored with its authoring mode and exact document text (so the source digest stays stable), and a build scheduled from it snapshots `profile-data-v2` instead of the legacy v1 shape. The worker picks the v2 runtime descriptor and assembles a profile-artifact-v2; Profiles verifies the v2 metadata field set and versions.

### Publication pointer

See ADR-018. `GET /api/v1/profiles/{profileId}/publication` returns `{artifactId, version, updatedAt, updatedBy}`; `PUT` sets an artifact or unpublishes with `artifactId: null`. Both require `If-Match` on the publication version (428 when missing, 412 when stale). A foreign artifact, an unaccepted policy or an unaccepted artifact format returns 422. `GET .../publication/history` returns the audit trail. Publication selects an existing successful artifact and never rebuilds; every profile starts with an explicit unpublished version.

`GET .../publication/validation` returns the pre-publication checklist. Builds record the profile content version they snapshot (`BuildJobs.ContentVersion`, copied to the artifact), so publishing an artifact built before the latest content save fails with `CONTENT_STALE`. Deterministic checks cover content shape, required text, resolved layout references, unused content, duplicate unique components and WCAG contrast warnings. `PUT` accepts `{artifactId, acceptWarnings, acceptModeration}`: errors block (`422 PUBLICATION_VALIDATION_FAILED`), moderation consent is always required, and warnings must be acknowledged. An accepted report is stored as an immutable `PublicationValidation` row referenced by the audit. The BFF relays all four routes.

Handles: every profile has a unique lowercase `Handle` (3–30 letters, digits or hyphens, reserved words refused), generated on creation when omitted and editable through `PUT /profiles/me/handle`. A rename stores the previous handle in `ProfileHandleAliases`; public lookup follows the alias to the current profile and returns the current handle. Creating a profile or renaming to a retained handle claims it: the alias is deleted in the same transaction and the address belongs to the new owner. `GET /api/v1/public/profiles/{handle}` is anonymous and returns only approved published profiles; `GET /public/profiles/{profileId}` on the content origin serves the currently published artifact with the artifact's CSP and no cookies. Both return 404 for unpublished or not-yet-approved profiles. The public SPA route `/p/{handle}` embeds that content-origin URL in a sandboxed iframe; the BFF static fallback serves `p.html` for handle paths.

Profile pictures: `POST /api/v1/profiles/{id}/avatar` stores a bounded upload as an `AvatarJob`; the separate `assets` worker claims it, decodes JPEG/PNG/WebP, applies orientation, and re-encodes a metadata-free 512x512 WebP. Profiles verifies the digest and dimensions, stores an immutable `ProfileAsset`, and serves it anonymously from `/assets/{id}` with immutable caching. The public artifact receives the content origin, uses absolute `/assets/{id}` URLs, and limits `img-src` to that origin. An AI approval on a page with an avatar is forced to `pending_human`, and the administrator reviews the image before publication. A background collector deletes assets older than `Avatars:RetentionHours` when neither current content nor the current publication references them; `POST /api/v1/assets/garbage-collection` lets an administrator run it immediately.

Profile content: `profile-data-v2` now carries `links[]` (maximum 20). Profiles normalizes and validates each URL as a public HTTPS URL without credentials, IP literals, `localhost`/`.local` hosts or whitespace; the runtime validates the same rules again. The trusted renderer shows the destination host next to each label and opens links in a new tab with no referrer. Artifact v2 permits sandboxed popups.

Profile directory lookup: authenticated eligible callers can use `GET /api/v1/profiles/search?q=` (display name or handle, optional `@`, 2–100 chars, ranked minimal summaries, max 10 results) and `POST /api/v1/profiles/summaries` (`{ownerIds}` max 100) to resolve active profiles for trusted social UI. Both live behind `ProfileAccess`/StableUser, exclude archived profiles and inactive account projections, exclude the caller from search, and return only `ownerId`, `handle`, `displayName` and optional `avatarAssetId` — never content or email. Search covers active profiles whether or not the profile page is published/approved; public anonymous delivery still requires publication/moderation approval. The BFF relays them as `/bff/profiles/search` and `/bff/profiles/summaries`.

Publication history and rollback: `GET /api/v1/profiles/{id}/publication/history` returns audit entries with the selected artifact's build time, revision and purged state. `PUT /publication` with an artifact id re-runs deterministic validation, moderation eligibility and consent checks; `POST /api/v1/profiles/{id}/publication/restore` restores a previously published, previously approved, non-revoked version and either commits immediately or returns 202 with a render job when the HTML was purged. `POST /api/v1/artifacts/{id}/revocation` (admin only) appends an immutable revocation; revoked artifacts return 404 publicly, fail publication validation with `ARTIFACT_REVOKED`, and cannot be republished or rolled back to.

Moderation: publishing creates a `ModerationReview` (`pending_ai`). The `moderator` service claims reviews over `/internal/v1/moderation-reviews`, sends the consented content to the provider and reports approve/reject. The AI decision is authoritative, so approval makes the page public. AI failure is retried and then moved to `pending_human`. An owner can appeal an AI rejection through `POST /api/v1/moderation/reviews/{id}/appeal`, which also moves it to `pending_human`. Accounts with the identity-provider `admin` role use `GET /api/v1/moderation/access`, `GET /api/v1/moderation/reviews`, `GET /api/v1/moderation/reviews/{id}` and `POST .../decision`. Public reads require `approved`; rejected artifacts cannot be published again. Admins are configured in `Admin:UserIds` and receive a token role claim; empty means no appeal access. The owner profile page shows publication history and a restore flow, including cold/purged artifact handling.

The owner sees the latest successful artifact through `GET /api/v1/profiles/{profileId}/page`, relayed by the BFF. The endpoint checks ownership, takes the newest artifact and issues a fresh preview capability; the HTML stays on the content origin. The dashboard embeds that URL in a sandboxed iframe, warns when a newer revision has not built, and offers a rebuild after content changes (a build snapshots the content at scheduling time). See ADR-017.

### Artifact retention and cold restore

Profiles bounds build-history storage with `Retention` settings (defaults in [CONFIGURATION.md](CONFIGURATION.md): keep 5 published versions, 7 published days, 14 unpublished days, 730 audit days, run every 60 minutes, batch size 500). `ArtifactRetentionService` runs up to 10 bounded batches per interval; each batch is a single PostgreSQL transaction and failures are logged and retried next interval.

- Published artifacts are never deleted while referenced by publication/audit/moderation history. When an old published artifact falls outside the retained newest-version and day windows, its heavy HTML bytes are purged (`Html = ''`, `PurgedAt` set) while its row, revision, build provenance, moderation review and publication audit remain. The current publication, latest build and artifacts with a pending moderation review are never purged.
- Artifacts that were never published are deleted after `UnpublishedDays` only when no review, validation, revocation, publication or audit references them and a newer artifact exists for the profile. Audit rows older than `AuditDays` are trimmed (0 disables audit trimming).
- Cold artifacts remain restorable from their saved recipe (immutable revision source + original build data snapshot). `POST /api/v1/profiles/{profileId}/publication/restore` with `If-Match` and `{artifactId}` republishes immediately when the artifact is warm; for a cold/purged artifact it schedules a replay build job and returns `202` with `{jobId, status: "rendering"}`. `POST /artifacts/{artifactId}/preview-sessions` behaves similarly for cold previews. Replay jobs use normal build claims/heartbeats/fencing, validate that source/revision/digest match the saved artifact, and hydrate the existing artifact identity (`PurgedAt` cleared) rather than creating a new history entry. Restoration is refused if the artifact was never published, revoked, unapproved by moderation, or has no saved recipe.
- Retention settings and behavior are exposed in [CONFIGURATION.md](CONFIGURATION.md); the worker and restore protocol is detailed in [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).

### AI generation runs

See ADR-015 and [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md). The generator target defaults to `document`: prompt v6 (plan/ranked/theme/repair v3 as applicable) produces `profile-document-v1` JSON derived from the document/capability schema, and Profiles turns a candidate into a profile-source-v2 revision whose build snapshots the same v2 content. Claims include a catalog of content ids and types (never their text); guided modes also receive the 23 style-catalog recipes and schema-derived vocabulary. `GENERATION_TARGET=code` keeps the legacy JSX/code target for comparison. Creators: `POST /api/v1/profiles/{profileId}/generation-runs` (`{prompt, baseRevisionId?, mode?, templateId?}`; 202, 429 when a run is active or the daily limit is reached), `GET /api/v1/generation-runs/{runId}`, and `POST /api/v1/generation-runs/{runId}/cancellation`. The BFF relays all three. Generation workers use `POST /internal/v1/generation-runs/claim`, `/{runId}/heartbeat` and `/{runId}/steps`, with outcome `candidate`, `invalid_output` or `provider_error`. Reports are idempotent per attempt. An oversized candidate is turned into repair feedback rather than a revision. Defaults are 3 model calls, 60,000 tokens per run and 20 runs per owner per day (`Generation:*` in `CONFIGURATION.md`). The 2026-12-16 document target and semantic rubric results are in [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md).

## Remaining work and next decisions

The [account lifecycle and service consistency](ACCOUNT_LIFECYCLE.md) milestone and the [social graph](SOCIAL_GRAPH.md) service (ADR-019) are implemented. One active profile per account is enforced by a filtered unique index; pre-existing duplicates are preserved as archived profiles and excluded from profile lookup. Creating another active profile returns HTTP 409.

OpenIddict, the dedicated ASP.NET Core BFF, the trusted Next.js frontend and publication/moderation/retention pipelines are implemented. Follow [AUTHENTICATION.md](AUTHENTICATION.md), [FRONTEND.md](FRONTEND.md) and [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md) for behavior, UI routes and operations. Still open: general `Idempotency-Key` handling and per-route rate limits for creator/social POSTs, generated OpenAPI/event contract publication, and permanent account-erasure/retention policy. Content ownership/audiences, feed and messaging remain the next separate social services; they follow [SOCIAL_PLATFORM_ARCHITECTURE.md](SOCIAL_PLATFORM_ARCHITECTURE.md).

References: [ASP.NET Core integration testing](https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0), [JWT validation](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0), [EF migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/).
