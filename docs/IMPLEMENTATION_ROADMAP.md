# Implementation roadmap

Baseline: 2026-10-13.

Product scope: a complete social platform with customizable profiles, friends, posts/feed and private messaging. The first profile milestone is one delivery slice, not the complete MVP. Follow [social platform architecture](SOCIAL_PLATFORM_ARCHITECTURE.md) for service ownership, internal modularity, communication and privacy requirements.

## Design requirement: flexibility as capabilities evolve

The project must allow profile capabilities and restrictions to evolve as implementation and research provide evidence. The spike establishes an initial supported subset; its allowlists are not permanent product requirements. A common tree representation does not require every profile to share the same visual structure.

### Boundaries to establish during scaffolding

- Keep authoring inputs separate from the versioned profile tree contract. The constrained JSX adapter translates source into the tree; a future visual editor or structured AI output can target the same contract without changing publication logic.
- Separate tree/schema validation, capability-policy checks, CSS validation, trusted rendering and artifact assembly. Keep these as cohesive modules with explicit inputs and outputs; they need not be separate services.
- Keep capability rules and limits in a versioned policy module. Validators, editor guidance and AI instructions must use the same policy definitions rather than independent copied allowlists. Enforcement remains server-side; client hints are not authorization.
- Keep the shared renderer independent of identity, storage, queue and AI-provider implementations. Profile data crosses an explicit typed boundary and never carries credentials.
- Keep revisions, jobs and publication dependent on artifact metadata and validation outcomes rather than specific JSX tags, CSS rules or renderer internals.
- Introduce abstractions only at these concrete boundaries. Do not build a general plugin framework, dynamic code loading or speculative services.

### Version and compatibility rules

Record source schema, tree schema, runtime, policy and artifact-format versions explicitly. A parser change and a capability-policy change are different changes; neither silently alters an existing artifact.

Published artifacts retain their exact runtime reference and validation provenance. Preserve required supported runtime assets while those artifacts remain eligible. Reinterpretation or migration creates a new revision/artifact and runs the required validation; it never rewrites immutable history. Security revocation can disable unsafe artifacts according to publication policy.

Unknown schema versions and unsupported capabilities fail with explicit diagnostics. Support new and existing versions deliberately; publishing and rollback still require a currently accepted, non-revoked artifact.

### Process for changing a capability

For additions, removals or changed limits:

1. State the user need, proposed behavior and supporting evidence. Identify whether the current restriction is experimental, a product choice or an enforced security boundary.
2. Identify affected schema, parser, renderer, CSS rules, asset delivery, browser policy and validation components.
3. Evaluate security, accessibility, performance/cost and compatibility where relevant. Define acceptance criteria and representative supported/hostile fixtures.
4. Update the versioned contract/policy and the relevant implementation modules together. Add migration behavior only if existing content requires it.
5. Record results and the decision in an ADR and update requirements and editor/AI guidance. Enable the capability only after its required checks pass.

Research may justify relaxing, extending or tightening restrictions. Flexibility means controlled, reviewable changes; it does not permit bypassing checks.

### Architecture acceptance before runtime-v1 is adopted

- Demonstrate that one representative added capability can be implemented through the contract, policy and renderer boundaries without changing revision storage, job lifecycle or publication business rules. Use a real intended capability, not a generic extension framework.
- Verify that existing fixtures keep their documented behavior under their recorded versions.
- Verify that unsupported capabilities and unknown versions are rejected with actionable diagnostics.
- Document which changes require a new policy version, schema version, runtime artifact or content migration.

## 0. Review the baseline

Read MVP_SPECIFICATION.md, ARCHITECTURE_DECISIONS.md and DOMAIN_AND_API_CONTRACTS.md together. They narrow the original thesis plan into an executable first milestone. Open decisions are tracked explicitly; none should be interpreted as verified security controls.

## 1. Prove the runtime and isolation boundary

Create a minimal fixed Profile.tsx/styles.css fixture, a trusted runtime entry point and a versioned source policy. Compare available isolation mechanisms against ADR-004. Record successful build and render evidence plus hostile-fixture results.

Exit: the supported source surface, enforced limits and build/preview isolation are demonstrated. Stop and revise the design if the host cannot enforce them. No LLM integration or public deployment is needed.

## 2. Scaffold the deployable application

Proposed monorepo:

- apps/web: trusted Next.js interface.
- services/profiles: .NET profile/revision/publication API; independently owned data.
- services/identity: authentication and account lifecycle boundary.
- services/social-graph: friend requests, friendships and blocking.
- services/content: posts and audience ownership.
- services/feed: timeline projections and authorized feed queries.
- services/messaging: conversations, message persistence and real-time delivery.
- services/worker: isolated-build orchestration and validation.
- runtime/contracts: versioned profile-tree, source and capability-policy contracts.
- runtime/authoring: constrained JSX-to-tree adapter, independent of the renderer.
- runtime/validation: schema, capability and CSS validation modules.
- runtime/renderer: shared trusted React renderer with versioned artifacts.
- runtime/profile-spike: retained experiment and fixtures; production modules are extracted deliberately.
- contracts: service-owned OpenAPI, integration event schemas and profile-runtime schemas; no shared domain entities.
- infra: reproducible local services and deployment configuration.
- tests: integration, contract, browser and security fixtures.
- docs: requirements, ADRs, threat model and acceptance evidence.

Implement services in the sequence below, with explicit application interfaces and infrastructure adapters from their first use. Define API/event ownership and outbox/inbox conventions during scaffolding; do not create empty placeholder services. Social graph, content, feed and messaging are required separate service boundaries, not optional future extraction.

Pin compatible toolchains after checking their official support and compatibility information. Add CI build, meaningful critical-path tests, dependency checks and reproducible local startup. Avoid empty service shells and generic abstractions without a concrete consumer.

## 3. Deliver the manual publication milestone

Implement authentication and ownership, PostgreSQL migrations, revisions, durable jobs, worker leases, artifact persistence, validation, preview, publication concurrency and audit. Build only the UI needed to exercise these behaviors.

Record evidence against AUTH-01 through PUB-03 and AUD-01. Include duplicate delivery, lease expiry, stale worker completion and stale publication tests.

## 4. Add AI through the existing lifecycle

Implement one generation provider adapter, structured source output, a recorded benchmark and semantic rubric. Repairs create child revisions and use the same build/validation pipeline. Enforce budgets and stopping criteria; compare initial generation with bounded repair on the same scenarios.

## 5. Deliver the social platform services

Implement the social graph service first (friend requests, accepted friendships, removal and blocking), then content ownership and post audiences. Build the feed service as a durable projection with current visibility enforcement. Implement private direct messaging as an independent service with membership checks, persisted history, deduplicated sends and authenticated real-time delivery/reconnect.

Each service separates domain rules, application use cases, persistence/integration adapters and HTTP/event entry points. Use synchronous contracts for authoritative authorization and asynchronous events for propagation. Record API/event versions and verify contract compatibility before integration.

Exit: GRAPH-01/02, POST-01, FEED-01, MSG-01/02 and INT-01 pass. Include stale-event privacy tests, blocked/unfriended sender scenarios, nonparticipant access, duplicate delivery, projection rebuild, partial failure and independent service restart. Social features stay in trusted application UI; the generated profile runtime never receives privileged social credentials.

## 6. Complete the thesis MVP and evaluate

Complete integrated acceptance across profiles, friendships, feed and private messaging. Improve editor UX, history, accessibility, moderation, backup/restore, retention and telemetry. Run functional, security, performance and recovery experiments. Document failures, costs and limitations.

Select optional research extensions only after the baseline is measured. Any requirement or architecture change records its rationale, affected contracts and updated acceptance evidence.

## Current status and next task

Status as of 2026-12-28:

- **Runtime and profiles implemented:** constrained runtime v1/v2, profile documents/policy v2, 23-style catalog, immutable revisions, bounded build/generation/moderation/avatar workers, private previews, AI generation/prompt v6 with semantic benchmark, publication/validation/moderation/appeals/revocation, handles/aliases, public `/p/{handle}`, links, avatars, retention/cold restore and trusted frontend. See [BACKEND_FOUNDATION.md](BACKEND_FOUNDATION.md), [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md), [FRONTEND.md](FRONTEND.md), [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md) and ADRs 014–018.
- **Authentication/account lifecycle implemented:** OpenIddict + BFF sessions, email confirmation/reset/lockout, live eligibility, account states/version/outbox/RabbitMQ projections/replay, operator commands and self-service deletion. See [AUTHENTICATION.md](AUTHENTICATION.md) and [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md).
- **Social graph implemented:** private friend requests/friendships/blocks, live Identity checks, transactional outbox events, BFF routes and `/friends` UI. See [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md) and ADR-019. Internal service authorization contract (`POST /internal/v1/social-graph/authorization/relationships`), machine-readable event fixtures (`contracts/social-graph/events/`), outbox replay (`--replay-outbox`) and processed-row pruning/backlog logging were added 2026-12-28.
- **Content C2 media pipeline implemented (2026-12-28):** `MediaAsset`/`MediaVariant`/`PostMedia` schema + migration, raw upload/status/delete endpoints, worker claim/heartbeat/completion endpoints with `ourspace.content-worker` scope (300 s leases/fencing, 3 attempts), bounded `media` worker mode using sharp + ffmpeg/ffprobe, normalized image WebP full/thumb, audio MP3 and video MP4+poster variants, attachment validation/rendering in posts and internal authorization, content-origin `/post-media/*` delivery + BFF same-origin proxy, `/posts` upload/progress/preview/alt/remove UI, immediate purge on post delete, retention garbage collection, `media` compose worker on internal network and ffmpeg in the worker image. See [CONTENT.md](CONTENT.md) C2 evidence.
- **Content C1 core implemented (2026-12-28):** `services/content` with its own PostgreSQL DB/migrations/runtime role (port 15436), Identity client `ourspace-content-service` (eligibility + Social Graph authorization scopes), real Social Graph authorization client, text posts with `public`/`friends`/`private` audiences, live block/friendship/eligibility enforcement, idempotent create, If-Match edit/delete, cursor pagination, internal `posts/authorize` contract, transactional outbox/events/replay/pruning, `contracts/content/events/` fixtures + contract tests, BFF `Posts` relay, trusted `/posts` UI, and deployment wiring (host `content-api.localhost`, exchange `ourspace.content`, backup v4). C1 intentionally rejects nonempty attachments and defers the lifecycle projection consumer; see [CONTENT.md](CONTENT.md) and ADR-020.
- **Known open policy/readiness items:** permanent account erasure/retention/cancellation and service-data cleanup, generated OpenAPI/event contract publication, general per-route rate limits/idempotency beyond content `POST /posts`'s `Idempotency-Key`, external runtime/media asset delivery/cache, arbitrary-code sandbox (disabled), internet hosting/recovery drills and optional code-target benchmark comparison.

**Next task:** implement phase C3 from [CONTENT.md](CONTENT.md) — reporting (`POST /posts/{id}/reports`), per-post moderation cases/queue/admin decisions with append-only audit, `content.post-moderated.v1` event + contract fixture, removal/restoration visibility and media purge, advisory AI text triage (never inspecting media/removing autonomously), trusted `/posts` reporting + admin UI, and the deferred content account-lifecycle projection consumer as appropriate. Then C4 feed projections and private messaging. Consult the user before further product or architecture decisions (for example moderation thresholds or appeal policy); arbitrary user JavaScript remains disabled and social UI stays in the trusted application.

## Runtime experiment results (historical)

The [runtime spike](RUNTIME_SPIKE_REPORT.md) demonstrated a constrained layout rendered through a shared React runtime, with 31 policy tests and one browser integration test passing. Arbitrary-code server isolation remains unverified and disabled; subsequent controlled runtime v1/v2/docs implemented the constrained declarative path rather than arbitrary JS execution.

## Runtime-v1 implementation baseline

The runtime separates typed schemas/policy, constrained JSX parsing, validation, React rendering and versioned artifact assembly; v1 remains the legacy baseline and v2 document/artifact semantics are in [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md). Root quality checks enforce strict typing, module import rules, formatting, schema drift, security/contract fixtures, spike regression and browser/accessibility behavior. See [RUNTIME_V1_CONTRACT.md](RUNTIME_V1_CONTRACT.md).

## Backend foundation delivered

Identity EF store/migrations, modular Profiles API, BFF sessions, PostgreSQL stores, atomic outbox/inbox processing, explicit migrations and limited runtime roles are implemented and covered by the backend gate. Trusted Next.js pages and the full profile/publication lifecycle are implemented; see [BACKEND_FOUNDATION.md](BACKEND_FOUNDATION.md), [FRONTEND.md](FRONTEND.md) and [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).

## Local deployment foundation

The local-only deployment uses Caddy HTTPS, Mailpit STARTTLS capture, separate PostgreSQL stores for Profiles/Identity/BFF/Social Graph/Content, explicit migrations, limited runtime roles, RabbitMQ TLS/outbox topology, encrypted persistent key rings, readiness checks, cleanup and version-4 backup/restore tooling. See [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md) and [CONFIGURATION.md](CONFIGURATION.md). Internet hosting and off-machine recovery drills remain separate work.

The [account lifecycle and service consistency](ACCOUNT_LIFECYCLE.md) and [social graph](SOCIAL_GRAPH.md) milestones are implemented; permanent erasure/retention policy remains open and does not block the current local-only development scope, but must be decided before claiming production hosting.
