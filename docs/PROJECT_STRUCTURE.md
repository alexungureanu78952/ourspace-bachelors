# Project structure

Status: updated 2026-12-28. This document maps the vertical-slice organization inside the existing
repository layout. Deployable boundaries, .NET projects, public routes, databases, migrations and
runtime contracts are unchanged. `contracts/social-graph/events/` and `contracts/content/events/` contain
the machine-readable event fixtures. `services/content` currently contains the `Posts` core and bounded media
processing/worker protocol files across Domain/Application/Infrastructure/API (plus `Media` garbage collection in
the API); moderation/reports (C3) slices are added to the same projects following the convention in
[CONTENT.md](CONTENT.md). The runtime worker has `media` mode under `runtime/worker/src/media/`; the BFF relays it
through its `Posts` slice and the trusted frontend renders/uploads through its `posts` slice.

## Repository map

```text
services/
  identity/        ASP.NET Core Identity, OpenIddict and account lifecycle service
  profiles/        Profiles service: profile, content, revisions, builds, publication, moderation, avatars
  social-graph/    Friend requests, friendships and blocks
  content/         Posts, audiences and (staged) media/moderation: Domain/Application/Infrastructure/Api slices
  bff/             Trusted browser session and service-routing adapter
  shared/          Transport/hosting conventions only (no shared domain model)
contracts/           Service-owned machine-readable event/API contract fixtures
frontend/          Trusted Next.js static-export UI embedded in the BFF
runtime/           Dependency-layered profile contracts, authoring, validation, renderer, artifacts and worker
tests/             Unit and PostgreSQL HTTP integration tests
tools/             Deployment and migration command-line helpers
scripts/, infra/   Quality gates, local deployment and Docker/Caddy configuration
docs/              Specifications, ADRs, operational guides and evidence
```

## Vertical slices inside services

Each service keeps its existing .NET projects and namespaces. Complexity is reduced by grouping files
inside those projects by feature slice, so one feature is found across Domain → Application →
Infrastructure → API without moving project boundaries or exposing internals across services.

### Profiles service slices

| Slice             | Domain                                                        | Application                                                                    | Infrastructure                                      | API                                                   |
| ----------------- | ------------------------------------------------------------- | ------------------------------------------------------------------------------ | --------------------------------------------------- | ----------------------------------------------------- |
| Profiles          | `Profiles/Profile.cs`, handle aliases, validation errors      | `ProfileOperations`, directory operations, profile stores                      | `EfProfileStore`, `EfProfileDirectoryStore`         | `ProfileEndpoints`, request DTOs, directory endpoints |
| Content           | `Content/ProfileContent.cs`                                   | `ContentOperations`                                                            | through `IProfileStore`                             | `ContentEndpoints`                                    |
| Revisions         | `ProfileRevision`, source bundles, revision errors            | `RevisionOperations`, `IRevisionStore`                                         | `EfRevisionStore`                                   | `RevisionEndpoints`, `CreateRevisionRequest`          |
| Builds            | `BuildJob`, artifacts, preview sessions, artifact verifier    | `BuildOperations`, `WorkerOperations`, `ArtifactRenditionPlanner`, build store | `EfBuildStore`                                      | `BuildEndpoints`                                      |
| Generation        | `GenerationRun`, `GenerationStep`, contracts, rejection error | `GenerationOperations`, `GenerationWorkerOperations`, settings, store          | `EfGenerationStore`                                 | `GenerationEndpoints`                                 |
| Publication       | `ProfilePublication`, audit and validation records            | `PublicationOperations`, `PublicationValidator`, publication store             | `EfPublicationStore`                                | `PublicationEndpoints`                                |
| Moderation        | `ModerationReview`, `ModerationSignals`                       | `ModerationOperations`, contracts, moderation store                            | `EfModerationStore`                                 | `ModerationEndpoints`                                 |
| Artifacts         | `ArtifactRevocation`                                          | `ArtifactOperations`, retention/revocation stores                              | revocation and retention stores                     | `ArtifactEndpoints`, retention service/settings       |
| Avatars           | `ProfileAsset`, avatar jobs/assets                            | `AvatarOperations`, `IAvatarStore`                                             | `EfAvatarStore`                                     | `AvatarEndpoints`, `AvatarGarbageCollector`           |
| Public profiles   | —                                                             | `PublicProfileOperations`                                                      | through profile/build/publication stores            | `PublicEndpoints`                                     |
| Account lifecycle | —                                                             | `IAccountEligibilityService`, `IAccountStatusLookup`                           | `AccountLifecycleState`, `EfAccountStatusLookup`    | `ProfilesAccountLifecycleConsumer`                    |
| Shared            | `CanonicalJson`                                               | `ProfileAccess`, `ICurrentUser`                                                | `ProfilesDbContext`, migrations, outbox persistence | `BoundedJson`, exception handler, auth/security       |

The API `Program.cs` is the composition root. Endpoint registration lives with each slice
(`MapProfileEndpoints`, `MapContentEndpoints`, `MapRevisionEndpoints`, and the existing
`Map*Endpoints` extensions). EF migrations intentionally remain in
`OurSpace.Profiles.Infrastructure/Migrations` because EF discovers them from that namespace/project.

### BFF slices

The BFF routes browser-session calls to Profiles, Social Graph and Content; it owns no social domain data.
Its API is grouped into `Account`, `Profiles`, `Content` (profile content), `Revisions`, `Builds`, `Generation`,
`Publication`, `Moderation`, `Avatars`, `Artifacts`, `SocialGraph`, `Posts` (content service posts), `Security` and `Shared`.
`Program.cs` contains only configuration, middleware and the composition calls; route mappings,
endpoint helpers, eligibility filters and SPA fallback each live in their slice file. Existing
`ProfilesBackend`, `SocialGraphBackend`, token and session types keep their public names.

### Tests

Test projects keep their existing names and namespaces. Test files are grouped by feature slice,
with cross-feature fixtures and fakes under `Support/`:

- `tests/OurSpace.Profiles.UnitTests/<Slice>/`
- `tests/OurSpace.SocialGraph.UnitTests/`
- `tests/OurSpace.Content.UnitTests/`
- `tests/OurSpace.Backend.IntegrationTests/<Slice>/`
- `tests/OurSpace.Backend.IntegrationTests/Support/`

## Frontend slices

The frontend keeps the Next.js `app/` route tree for static export. Each `app/**/page.tsx` file is a
thin route entrypoint that imports its page from `frontend/features/<slice>/`; routes, markup,
localized text, API paths and CSRF/If-Match semantics are unchanged. Shared plumbing lives in
`frontend/shared/`.

| Frontend slice   | Responsibility                                                                                          |
| ---------------- | ------------------------------------------------------------------------------------------------------- |
| `account`        | Authenticated shell, auth guard, account drawer, theme and language controls                            |
| `home`           | Signed-out landing page                                                                                 |
| `onboarding`     | Profile creation form (`/create`)                                                                       |
| `profile`        | Profile dashboard (`/profile`): preview, publication, moderation, generation and handle/content summary |
| `content`        | Structured profile content form (`/edit`)                                                               |
| `editor`         | Visual document editor (`/editor`): document model helpers, preview, style/layout/theme/AI panels       |
| `design`         | Source/code workspace (`/design`)                                                                       |
| `moderation`     | Moderation queue and decisions (`/moderation`)                                                          |
| `friends`        | Social graph search, relationship lists, actions and feature API (`/friends`)                           |
| `posts`          | Trusted content-service UI (`/posts`): create/edit/delete posts with audience selection and pagination  |
| `public-profile` | Public profile route (`/p`)                                                                             |

Shared code contains only cross-feature UI primitives, HTTP/CSRF helpers, i18n provider with
per-feature message modules, and semantic theme/layout styles.

## Rules for new work

- Add a feature's files to its slice across the existing projects; do not grow top-level layer
  folders again with unrelated features.
- Only genuinely cross-cutting transport, identity/session and authorization helpers go in
  `Shared/`. A slice must not import another slice's internal implementation when a shared
  contract or service boundary exists.
- Keep public routes, status/error contracts, event contracts and database migrations stable unless
  a separate API/schema decision is made.
- `runtime/` remains a dependency-layered compiler pipeline (contracts → authoring/validation →
  renderer/artifacts → worker); its boundaries are enforced by ESLint import restrictions rather
  than feature-slice folders.
- New tests go under the matching feature folder in the existing test projects.
