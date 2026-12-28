# Architecture decisions

Status: initial baseline, 2026-10-13. Revisit decisions when evidence changes; record reason, impact and superseding decision.

## ADR-001: Separate platform code from profile code

Decision: Next.js provides the trusted application interface; .NET provides the application API; PostgreSQL persists application data. User profiles target a controlled React runtime rather than arbitrary Next.js projects.

A source bundle contains a manifest, one Profile.tsx module and one styles.css file. Profile.tsx exports a default component receiving a versioned, read-only ProfileData value. It may import only explicitly allowlisted runtime modules. The builder supplies a fixed entry point, dependencies and configuration; creators cannot change install scripts, package versions, build plugins or server code.

The initial runtime disallows external scripts, remote assets, arbitrary network access, browser persistence and platform API calls. Broader capabilities require an explicit contract and threat-model update. React is a rendering interface, not a security boundary: runtime restrictions require static checks plus enforced isolation and browser policy.

Consequence: smaller supported surface and repeatable builds; some designs and interactions will be unsupported. A compatibility spike must verify parsing, CSS policy, bundling and runtime behavior before runtime-v1 is frozen.

## ADR-002: Deploy application API and worker separately

Decision: the first delivery slice begins with a web application, profile application API and independently deployed build/validation worker. The full platform additionally requires independently deployed social graph, content, feed and messaging services, plus an identity boundary, as specified in [social platform architecture](SOCIAL_PLATFORM_ARCHITECTURE.md). Each service separates domain, application, infrastructure and transport responsibilities. Give identity/access, profiles/revisions, generation/jobs and publication explicit internal module ownership. Shared business logic must not depend on worker or web framework details.

The API is the authenticated entry point; a dedicated gateway is unnecessary until routing or operational requirements justify it. The worker processes untrusted inputs outside the API process. AI generation uses a provider adapter and produces the same source bundle as manual editing.

Use one PostgreSQL host initially if useful locally, with service-owned databases/schemas, credentials and migrations. Cross-service SQL access and shared business tables are prohibited. Within a service, modules own their tables. The API owns authoritative application state; workers claim jobs and submit results through an internal authenticated API, rather than modifying unrelated tables. Store artifact payloads behind an artifact-store interface.

A durable database-backed job queue is sufficient initially. Job creation and revision persistence share one transaction. Claims use leases and fencing tokens; expired claims can be retried. A message broker remains optional. The required social services communicate through owned versioned APIs/events; additional service splits beyond these boundaries require a documented need.

Scope clarification: API and worker are only the initial profile subsystem. Friends, posts/feed and private messaging are required product services; baseline messaging is distinct from optional end-to-end encryption. ADR-008 and SOCIAL_PLATFORM_ARCHITECTURE.md govern their integration.

## ADR-003: Immutable revisions and artifact-based publication

Decision: source revisions are immutable. Every build records the revision, source digest, runtime version, dependency-lock digest and policy version. A successful result produces an immutable artifact and artifact digest.

The publication record points to an eligible artifact. Editing creates another revision and never mutates publication. Rollback is a new audited publication change referencing an existing eligible artifact.

Build success and policy acceptance are separate facts. Manual edits, model repairs and retries do not bypass either check. A policy change may make an old artifact ineligible for new publication; emergency revocation can also disable an existing publication.

Consequence: additional storage, but traceable validation, predictable rollback and reproducible experiments.

## ADR-004: Treat isolation as an initial requirement

Decision: execute builds in ephemeral isolated environments without secrets, host filesystem mounts, container-engine access or outbound network. Supply dependencies from a prebuilt trusted image, use a read-only base filesystem, bounded temporary storage, an unprivileged identity and enforced resource/time limits.

The worker orchestrates execution; user source is never loaded into the API or worker host process. A container alone is not assumed to be an adequate adversarial-code sandbox. Select and verify a suitable isolation mechanism during the spike. Unsupported local isolation blocks execution instead of silently falling back to host builds.

Preview and published artifacts use a different site boundary from the authenticated application, with no shared authentication cookies. Browser rendering uses restrictive CSP and a sandboxed iframe without same-origin permission. Start with a trusted preview host fetching the authorized artifact and rendering it without exposing its credential to user code. Define any postMessage protocol with exact sender/source checks and an explicit schema.

Artifact serving must enforce authorization for private previews, safe paths, MIME types, response headers and size limits. Public artifacts receive no platform session. Threat fixtures verify behavior; scanners and semantic scores are additional checks, not isolation guarantees.

## ADR-005: Bound and observe asynchronous work

Decision: jobs have explicit lifecycle states, retry classes, leases and execution budgets. Retries apply only to transient infrastructure failures; invalid source is a terminal result. AI repair creates a new revision and records its parent, prompt/rubric/model configuration and usage metadata.

Define per-run attempt, time, token/cost and output-size budgets before enabling a real provider. Cancellation and lease loss prevent a worker from committing stale results. Correlation identifiers connect API requests, jobs, build attempts and audit events.

Consequence: more lifecycle logic, but controlled costs and recoverable work. Do not create a multi-agent framework until a measured baseline justifies it.

## Decisions resolved or remaining from the initial evidence list

Status as of 2026-12-17 (this section is historical tracking; later ADRs above are authoritative):

- Framework/toolchain versions and lockfiles: **resolved** — .NET 10, Node 24, pinned SDK/runtime images, NuGet/npm lockfiles.
- Isolation backend for arbitrary user code: **not enabled** — the shipped runtime is constrained declarative TSX/document + CSS with sandboxed iframe/CSP and worker process isolation; arbitrary JavaScript remains disabled pending a verified adversarial sandbox.
- Runtime-v1 AST/CSS rules, numeric limits and hostile fixtures: **resolved for v1** in [RUNTIME_V1_CONTRACT.md](RUNTIME_V1_CONTRACT.md); v2 document/policy rules in [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md).
- Identity provider/session/cookie policy: **resolved** — Identity/OpenIddict, dedicated BFF, account lifecycle; see [AUTHENTICATION.md](AUTHENTICATION.md), [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md).
- Artifact storage and credential-free preview delivery: **resolved locally** — PostgreSQL artifacts, tokenized content-origin previews, sandbox CSP; external public hosting/CDN/capacity deployment remains future work.
- Semantic rubric, benchmark prompts and model budgets: **resolved as implemented/advisory** — provider-neutral generation, bounded runs, prompt v6/style catalog, rubric and recorded benchmark results; see ADR-015 and [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md).
- Retention, account deletion and backup/restore: **partially resolved** — artifact/avatar retention, broker-aware version-3 local backup/restore and projection replay are implemented; permanent account erasure/retention period, deletion cancellation and data cleanup of service-owned records remain open pending an explicit policy decision.

## ADR-006: Proposed constrained layout artifact after runtime spike

Status: provisional direction, supported by the local spike; runtime-v1 is not frozen.

The [runtime spike report](RUNTIME_SPIKE_REPORT.md) records a supported declarative TSX -> JSON tree -> trusted React renderer path. Source is parsed as a layout notation rather than executed as a React program. A shared renderer can avoid bundling dependencies per profile revision; immutable artifacts still preserve revision/validation/publication invariants.

For the constrained path, replace arbitrary-program compilation with source-policy parsing, typed layout-schema validation and trusted artifact assembly. Keep CSS validation and isolated browser rendering. Do not assume source imports, hooks, loops or event handlers are supported. Unrestricted React remains disabled until a verified execution sandbox exists.

This qualifies ADR-001's code-generation surface: React describes the rendering technology, while the default user capability is a declarative subset. It does not supersede ADR-004's requirements for any future executable-code path. The spike's localhost origins, local parser limits and embedded runtime are experimental; see its remaining gates before treating this as a production runtime.

## ADR-007: Evolve profile capabilities through explicit versioned boundaries

Decision: the implementation must separate authoring adapters, the profile-tree contract, capability policy, validation, trusted rendering and artifact assembly. The spike's supported subset is an initial evidence-backed constraint, not a permanently fixed feature set or a mandatory visual template.

Follow the [flexibility requirements and capability-change process](IMPLEMENTATION_ROADMAP.md#design-requirement-flexibility-as-capabilities-evolve) when adding, removing or changing capabilities. Revisions and publication depend on versioned artifacts and validation provenance, not renderer-specific element rules. Preserve immutable history and deliberate version compatibility; security revocation remains available.

Consequence: local module boundaries and explicit version metadata are required from scaffolding. General plugin systems and speculative service abstractions are not required. Restrictions can evolve with research, but changes must include applicable acceptance evidence before being enabled.

## ADR-008: Complete social platform with independently owned modular services

Decision: friendships, posts/feed and private messaging are required product scope. The profile subsystem is delivered first; it is not the full MVP. Define social graph, content, feed and messaging as separate service boundaries and give each service domain/application/infrastructure/transport modules.

Follow [social platform architecture](SOCIAL_PLATFORM_ARCHITECTURE.md) for authoritative ownership, API/event contracts, outbox/inbox processing, service authentication and visibility enforcement. Shared local infrastructure does not permit direct cross-service database access. Social integrations are hosted in trusted application UI, not privileged generated profile code.

This supersedes ADR-002's earlier suggestion that the API/worker decomposition could describe the full system or that social services were merely optional later splits. Public profile rendering must remain independent of messaging/feed availability. Baseline private messaging is required; end-to-end encryption remains separately evaluated.

## ADR-009: Testable identity and profile-service foundation

Decision (2026-10-20, agreed with the user): use dedicated ASP.NET Core Identity persistence, .NET 10, EF Core/PostgreSQL, stable user IDs and a future HttpOnly browser session through a trusted backend. Application operations receive an ICurrentUser abstraction; production HTTP code adapts validated claims. Test authentication belongs exclusively to test assemblies; authorization and ownership rules are never bypassed.

Profiles and identity own separate databases and migrations. Real PostgreSQL integration tests complement fake-store unit tests. The first delivered behavior is create/read private profiles with server-derived ownership and an atomic outbox record.

The profiles API's JWT validator is a provider-neutral boundary, not a choice of token server or a completed login system. The user subsequently approved OpenIddict and a dedicated .NET BFF in ADR-010; account-flow behavior is now approved in ADR-011. See [backend foundation](BACKEND_FOUNDATION.md) for implemented behavior, validation and remaining gaps.

## ADR-010: Self-hosted OpenIddict and a dedicated .NET BFF

Decision (2026-10-20, explicitly approved by the user): use OpenIddict alongside ASP.NET Core Identity and implement browser sessions in a dedicated ASP.NET Core BFF. Next.js remains the UI. The user accepts the additional implementation/maintenance effort in return for control and learning value.

Tokens remain server-side and services retain their own authorization checks. Preserve the existing test adapters. Follow [the authentication implementation plan](AUTHENTICATION_IMPLEMENTATION_PLAN.md) for the first real sign-in milestone and its acceptance checks. Registration/verification behavior and production operational details are not implicitly approved by this technology decision.

## ADR-011: Confirmed-email accounts and replaceable delivery

Decision (2026-10-20, approved by the user): public email/password registration requires confirmed email before login; support password reset and account lockout. Deliver links through IAccountEmailSender, with SMTP for actual delivery and a captured sender in tests. Keep real account policy enabled in tests. The dedicated BFF stores encrypted session tickets in its own PostgreSQL database; only protected session references reach browser cookies. See [authentication policy and deployment limits](AUTHENTICATION.md).

## ADR-012: Reproducible local Docker deployment

Decision (2026-10-20, approved by the user): deploy locally using Caddy as the HTTPS gateway and Mailpit as the captured mailbox. Persist separate encrypted Identity/BFF key rings and databases; apply schema migrations through a one-shot privileged job and run services with limited database roles. Generate ignored credentials and certificates rather than embedding secrets in images or source. The user explicitly approved disabling SMTP revocation-list checks only for the generated local CA in LocalDocker, because that CA has no CRL service. Keep TLS, hostname and CA-chain validation; reject that setting in production. See [local deployment](LOCAL_DEPLOYMENT.md) for operational scope and verification.

## ADR-013: Deliver the profile/AI pipeline before account lifecycle

Status: implemented; both profile/AI pipeline and the subsequent [account lifecycle and service consistency](ACCOUNT_LIFECYCLE.md) increment are complete (2026-12-17). The original sequencing decision (2026-11-22, approved by the user) was to implement owned profile revisions, the build/validation worker with private preview, and AI generation/repair through that pipeline before account lifecycle. The lifecycle design was implemented afterwards and is now a live control; its remaining permanent-erasure/retention policy is tracked in [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md).

Rationale: AI-assisted profiles are the thesis's primary contribution and need the most evaluation time; lifecycle controls add little to the demonstration. The reordering is accepted only while the following constraints keep the later lifecycle work additive rather than a refactor:

- Every private Profiles operation (profiles, revisions, build jobs, generation runs, preview sessions, publication) authorizes through the application-layer current-user check in its operations class. No endpoint, worker or adapter reads ownership or the caller identity elsewhere. The future eligibility port is added at that single point.
- Public artifact delivery resolves visibility through one query path, so a later local account-status projection is a single additional condition.
- Long-running work (build jobs, generation runs) records the owner and supports a cancelled terminal state. A later suspension cancels queued work and re-checks eligibility before committing results, without changing job state machines.
- Revision, job and publication records never store account status. Account state stays owned by Identity and is projected, not copied, into new tables.
- Integration events continue to use the existing Profiles outbox envelope; adding a dispatcher later does not change producers.

Consequence: the demo-critical path arrives months earlier; a period exists in which a suspended account is not blocked by Profiles. This is acceptable for the local-only deployment and must be resolved before any public hosting.

## ADR-014: Validation worker, service credential and preview origin

Status: implemented 2026-11-22 under ADR-013; recorded for user review. Each point can be revised independently.

- Build worker: a TypeScript process under runtime/worker wraps the existing assembleArtifact. It claims jobs from Profiles over the contracted internal endpoints, with fencing tokens and 60-second leases. Profiles stays the only owner of job, attempt and artifact state; the worker has no database access.
- Per-attempt bounding: each attempt runs in a new Node child process. The child gets an empty environment and runs under Node's permission model (reads limited to the compiled runtime, dependencies and package.json; no writes, child processes, worker threads or addons). It also has a 128 MB heap limit, a 10-second wall-clock limit and a 4 MB output limit. Timeouts and crashes are terminal failed results (BUILD_RESOURCE_LIMIT) and are not retried; only infrastructure failures are retried. This bounds a parser that never executes submitted code. It is not the adversarial arbitrary-code sandbox required by ADR-004, which stays disabled.
- Network: in Docker, the worker sits on an internal network whose only peer is the gateway, so it has no outbound internet access. The Node permission model in Node 24 does not restrict sockets; the network boundary comes from the container.
- Service credential: the worker uses OAuth client credentials from Identity (client ourspace-worker, scope ourspace.worker, audience ourspace.profiles), as planned for service credentials in ACCOUNT_LIFECYCLE.md. The browser client cannot request the worker scope. Worker tokens carry a non-GUID subject and are refused by user endpoints; user tokens are refused by worker endpoints.
- Artifact acceptance: Profiles recomputes the HTML and header digests and binds sourceDigest to the revision. It accepts only the runtime's exact header set with the expected CSP shape, then stores the artifact immutably (UPDATE is rejected by trigger). It does not re-run JSX/CSS validation; the worker is trusted for that.
- Preview delivery: previews are served only from a separate content origin (content.localhost locally) by an anonymous endpoint, authorized by a random 256-bit token. Only the token's SHA-256 is stored, and the token expires after 10 minutes. The content origin carries no application cookies; the artifact's own CSP sandboxes the document and restricts framing to the application origin. Locally, app.localhost and content.localhost are same-site; production needs a separate registrable domain.
- Data: a build embeds a snapshot of the profile data taken when it is scheduled. Editing the display name or bio afterwards needs a new build.

## ADR-015: Provider-neutral AI generation through the build pipeline

Status: implemented 2026-11-22 under ADR-013 (user-approved: generic provider integration). Validated with a scripted provider, a fake OpenAI-compatible server and a real OpenCode Go run on 2026-12-16 (see [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md)).

- Orchestration: Profiles owns a GenerationRun record. A worker claims one model call at a time (120-second lease, fencing token) and reports it. A usable candidate becomes an immutable revision (origin ai, or repair with the previous candidate as parent) and an ordinary build job, so AI output passes exactly the validation that manual edits pass. When that build finishes, the run either succeeds with its artifact, or becomes claimable again with the validator's diagnostics as repair feedback. No lease is held while the build runs. The run advances in the same transaction as the build result, whether the build ends through completion, cancellation or lease expiry.
- Budgets: 3 model calls and 60,000 tokens per run by default (configurable). A call counts when it is claimed, so a worker that crashes after spending tokens still consumes an attempt. Transient provider errors are retried up to 3 times without consuming the repair budget. Other limits: one active run per profile (also enforced by a partial unique index) and 20 runs per owner per day. An exhausted run keeps its last candidate and findings so the creator can fix it by hand.
- Provider boundary: generation code depends only on ModelProvider.generateObject(system, user, JSON schema, token limit). Adapters: anthropic (official SDK, structured outputs, server-side refusal fallback on by default), openai-compatible (Chat Completions wire format with json_schema, json_object or prompt-only JSON, covering OpenAI, OpenRouter, Mistral, Groq, Ollama and vLLM), and scripted (tests and demos). Switching providers is configuration only (LLM_* variables plus a key file). Each step records provider, model, prompt version, token usage and latency.
- Prompt: built from the same capability policy module the validator enforces, and versioned (PROMPT_VERSION). The creator's description and profile text are fenced and declared as content, not instructions. The validator, not the prompt, is the security boundary.
- Isolation: generation runs as a separate process (the generator service) with internet access to reach the provider. It never parses or builds profile source; the build worker stays on its internal-only network. The API key is a secret file mounted only into the generator; Profiles, the BFF and the browser never see it.
- Data protection (revised 2026-11-22 at the user's request; prompt version profile-prompt-v2): profile data (display name, bio, sections) is never sent to the provider, nor to the generator process. Layouts bind it at render time, so the model designs for described value ranges instead. The provider receives only the system prompt, the creator's description, and layout code: the previous AI candidate during a repair, or the creator's current layout when they choose to start from it. The UI states this, because both the description and hand-written layout text can still contain personal details. Choose a provider whose data-retention terms suit the deployment.
- Evaluation: npm run benchmark runs fixed scenarios through the production prompt, adapter, sandboxed validator and repair loop. It reports first-try validity, success rate, calls, tokens and latency per scenario, and can run the document and code targets side by side (--target both). `--semantic` adds one separate rubric model call per successful scenario (`profile-semantic-rubric-v1`): a strict structured reply scoring styleAccuracy, layoutFit, readability and briefAdherence from 1 to 5 plus notes, aggregated per report/target with rubric token usage. Rubric failures are recorded as errors on the scenario and never break generation metrics.
- Document target (2026-11-22): GENERATION_TARGET defaults to document, using profile-prompt-v3 and a structured-output schema derived from the document Zod definitions. The generator receives the creator's description, the previous/current document and a catalog of content ids and collection types; it never receives the text of any content item. Generated documents become profile-source-v2 revisions and pass the same build as manual documents. The code target stays behind GENERATION_TARGET=code for comparison.
- Style catalog (2026-12-16): prompt v4 and plan/ranked/theme/repair v2 share 23 typed retro, modern and seasonal recipes with the visual editor. Guided plans may omit theme/layout/density for exact preset reuse; freeform documents receive the same recipes and surface/divider semantics. Avatar presence remains an opaque catalog entry, never image data. See PROFILE_STYLE_CATALOG.md for research and accessibility constraints.
- OpenCode Go: the documented OpenAI-compatible setup points at https://opencode.ai/inference/go/openai/v1 with deepseek-v4.1-flash and json_object output. Each request carries x-opencode-session derived from the generation run id so the gateway can route and cache the conversation.

## ADR-016: Profile document, component catalog and policy v2

Status: approved 2026-11-22 with the decisions D1–D4 in [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md). Phase 1 is implemented 2026-11-22: runtime core, eject round trip, worker dispatch, Profiles content storage, the content form, document revisions, v2 build snapshots and the visual editor. Phase 2 (document-target generation, schema-derived prompts v6/v3 and the semantic rubric) is implemented; the real-provider document benchmark is recorded in [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md).

- Authoring: a typed profile document (components + theme) is the primary format for both the visual editor and AI generation. Hand-written JSX remains available as a one-way eject. Content (name, bio, lists, facts) is a separate record, bound at render time, and never sent to the provider.
- MVP catalog: header, about, section(s), list, facts and divider (the text and layout group). External links and the profile picture are phases 3 and 4; the social slots only record where the trusted application places its own components outside the artifact.
- Compiler: runtime/document is a pure, deterministic module. It turns a document into a profile-tree-v2 plus CSS without I/O, and the output still passes validateTreeV2 and validateCssV2. Artifact v2 records the document, compiler, tree, data, runtime and policy versions. The v1 runtime and artifacts remain accepted unchanged.
- Policy v2: adds `linear-gradient`, `radial-gradient` and `minmax()`, the exact pseudo-classes `:hover`, `:focus` and `:focus-visible`, selector parsing with postcss-selector-parser, and the properties `text-transform`, `list-style-type`, `overflow`, `overflow-wrap`, `aspect-ratio`, `object-fit` and `grid-column`. It adds no at-rule, `url()`, custom property, transition or animation. `@media` stays deferred.
- Divider field: the component's shape selector is named `divider` (`line` | `space` | `dots`) so it does not collide with the common `style` object. This is the one naming correction to the approved specification.
- Unique components (2026-11-23): `header`, `about`, `sections` and `facts` may appear once per document. The editor disables a second copy, the validator rejects one, and AI prompts state the rule. Facts are label/value pairs only; the legacy group title is ignored and no longer edited or rendered.
- Warnings: WCAG 2.2 contrast is computed for text/surface, muted text/surface, accent text/accent and text against every background stop. Findings are warnings with JSON-pointer paths and never block a build (open decision O3 remains warn-only).

## ADR-017: Owner page delivery and the edit-to-page flow

Status: implemented 2026-11-22. Publication is still out of scope.

- One destination: `/profile` is the owner's page dashboard. It shows the latest successfully built artifact in a sandboxed iframe, alongside content summary, the AI prompt and links to the visual and code editors. After login the landing page routes here.
- Delivery: `GET /api/v1/profiles/{profileId}/page` (relayed as `/bff/profiles/{id}/page`) checks ownership, finds the newest artifact for that profile and issues a fresh 256-bit preview capability. The artifact HTML is still served only by the separate content origin; the application origin never serves artifact bytes. A missing build returns 404, a non-owner gets the same 404.
- Cache and leak control: the endpoint is owner-only and returns a short-lived URL; it is never included in the public profile response. Preview tokens are stored as SHA-256 hashes, expire after ten minutes and are anonymous by design, so the iframe carries no application cookies.
- Editing round trip: the visual editor and AI generation both create immutable revisions and schedule ordinary builds. Content saving and rebuilding are one action: after a successful content save the form schedules a build of the latest revision, shows progress, and navigates to the dashboard only after the new artifact exists. The dashboard also refreshes when the window regains focus. It compares the newest revision with the built artifact's revision and warns when a newer draft has not built successfully.
- Security boundary: LLM output is untrusted input. Document schema, content-reference checks, policy v2, the sandboxed build worker, artifact verification and the content-origin CSP remain the only security decisions. LLM review or semantic quality checks may be added as advisory diagnostics, but they must never authorize a build, a preview or publication, and they never receive profile content text.
- Client preview: the editor compiles in the browser only for feedback. The compiler is pure and emits scoped, generated CSS with no URL or at-rule capability; saving always goes through the server build before the page is shown as the current page.

## ADR-018: Publication, validation and public profiles

Status: publication pointer, eligibility, audit, deterministic pre-publication validation, handles, anonymous public delivery, AI-first moderation with owner appeals and an admin role, publication history/rollback, artifact revocation, username aliases, external links, profile pictures with human image review, avatar garbage collection and artifact retention/cold restore implemented 2026-11-23/2026-12-07. The account lifecycle and social graph are now implemented; permanent account erasure/retention policy remains open before public hosting.

- Publication is a pointer: `ProfilePublication` stores the current artifact, a monotonically increasing version and the last actor/time. Publishing, unpublishing and rollback only select an existing artifact; they never rebuild or mutate one. Every change writes an append-only `PublicationAudit` row in the same transaction.
- Concurrency: publication changes require `If-Match` with the version. A stale version is 412; a lost database race is also 412. New profiles start with an explicit unpublished version. Existing profiles are backfilled by migration.
- Eligibility: the artifact must belong to the profile, come from a successful build, and use an accepted artifact format and policy version. Repository revocation and policy sunset checks are added at this same point when those features exist.
- Public address (approved 2026-11-23): a unique, case-insensitive profile handle, exposed at `/p/{handle}`. Handles are reserved against routes and impersonation; profile IDs remain internal.
- Username aliases (implemented 2026-11-23, approved by the user): renaming retains the old handle as a redirect to the profile's current handle until another account requests that handle. Claiming it removes the alias and transfers the address to the new owner. The public response returns the current handle, and the `/p` client replaces the address with the canonical one. This keeps old links working without creating permanent handle squatting.
- Audience (approved 2026-11-23): anonymous visitors can read published profiles; unpublished profiles return 404. A “people you may know” surface belongs to the later social-graph milestone.
- Pre-publication validation (approved 2026-11-23): publication revalidates content and artifact together. Errors block; warnings (including low contrast) require an explicit confirmation, never a block. The exact artifact that passed validation is the one published.
- Moderation consent (approved 2026-11-23): publishing requires consent that the content may be reviewed by an AI-assisted moderator and by a human moderator under the Terms of Service. Deterministic checks remain the security gate; AI and human moderation are content-policy gates with stored outcomes. The AI moderator may receive published content only after consent.
- Revision visibility (implemented 2026-11-23): profile source, revision history and manifests are owner-only. The public surface exposes only the display name, username and rendered artifact. The `admin` role grants moderation powers only; it is not a blanket grant to read another owner's revisions. Operators who need broader audit access should get a separate, explicitly audited permission rather than reusing moderation.
- Moderation pipeline (implemented 2026-11-23): publishing creates a `ModerationReview` and records the publication pointer, but the public endpoints return 404 until the review is approved. The separate `moderator` service claims pending reviews with a 120-second lease, sends the consented content to the configured provider and records approve/reject with categories and reason. The AI decision is authoritative: approval makes the published page public, rejection keeps it hidden. AI failure is retried, then handed to a human after three attempts. A rejected artifact cannot be published again, but its owner may appeal with a short explanation, which moves the review to `pending_human`. Only accounts with the identity-provider `admin` role can decide appeals or AI failures. Role assignment is configured in `Admin:UserIds` and emitted as a token claim; public endpoints and the human queue check the same review row.
- Publication history and rollback (implemented 2026-11-23): the owner dashboard lists publish, unpublish and rollback audit entries with artifact timestamps. Restore selects an existing artifact through the normal publication path, so it revalidates content and artifact and reuses that artifact's moderation review. Unpublish is an explicit versioned change.
- Artifact revocation (implemented 2026-11-23): an administrator can append a revocation record for an artifact with a reason. Revocation is final for that artifact: public metadata and bytes return 404, publication validation reports `ARTIFACT_REVOKED`, republishing and rollback are refused, and the matching moderation review becomes rejected. The immutable artifact and audit history remain.
- External links (implemented 2026-11-23): profile-data-v2 carries up to 20 links. Both Profiles and the runtime accept only normalized public `https` URLs without credentials, IP literals, `localhost`, `.local` hosts or whitespace. The trusted renderer emits labelled anchors with the destination host in the visible text, `rel="noopener noreferrer nofollow ugc"`, `target="_blank"` and `referrerpolicy="no-referrer"`. Artifact v2 and the preview iframes allow popups. Code-mode JSX still offers no `href` attribute, so destinations can only arrive through validated content.
- Profile pictures (implemented 2026-11-23): uploads become bounded `AvatarJob` rows; a separate `assets` worker decodes JPEG/PNG/WebP, applies EXIF orientation, and re-encodes a metadata-free square 512x512 WebP. Profiles verifies the bytes, digest and dimensions, stores an immutable `ProfileAsset`, and serves it from the content origin at `/assets/{id}`. The avatar id is a capability. Artifact v2 receives the content origin in its claim, emits absolute asset URLs, and limits `img-src` to that origin. Assets are served with `Cross-Origin-Resource-Policy: cross-origin` because the sandboxed artifact has an opaque origin. Because the text model cannot inspect image pixels, an AI approval for a page with an avatar is forced to `pending_human`; the administrator reviews the actual image before it becomes public. A background collector removes assets older than the configured retention when neither current content nor the current publication references them; historical artifacts may stop showing a deleted picture by design.
- Static artifacts remain the model. Content changes require a new build and a new publication; the published artifact is immutable and does not change when the draft changes.

## ADR-019: Social graph service and private relationship baseline

Status: baseline rules approved by the user; initial implementation completed 2026-12-17. See [social graph](SOCIAL_GRAPH.md) for the concrete API, event and deployment contract.

- Separate service and database: friend requests, accepted friendships, removal and blocking belong to `services/social-graph` with its own PostgreSQL store, migrations, runtime role and outbox. It does not join or write other services' tables.
- Pair rules: at most one pending request per unordered pair; a reverse pending request auto-accepts into a friendship; either friend may remove it.
- Privacy: requests/friend lists are participant-only and caller-visible relationship state does not disclose being blocked by another account.
- Blocking: stored one-directionally, enforced both ways, removes existing friendship and cancels pending requests, and never restores them on unblock.
- Authorization: caller eligibility and account version are checked live against Identity; request targets must be Active and confirmed. Authority outages deny access with 503.
- Writes and events: state and outbox rows commit atomically; pair-scoped operations serialize with PostgreSQL advisory locks. The service publishes versioned relationship events with confirmed outbox delivery to its own topic exchange. Feed/messaging consumers remain future work.
- Trusted UI only: BFF routes and the `/friends` page own browser access; generated profile runtime never receives social credentials.
- Current limits: no downstream graph event consumers, list pagination or general per-route rate-limit/idempotency policy yet; account suspension/deletion retention for graph rows remains under the pending erasure/retention policy. Outbox replay, processed-row pruning and machine-readable event schemas are implemented; service-to-service relationship/block decisions use `POST /internal/v1/social-graph/authorization/relationships`.

## ADR-020: Content service, post audiences, media and reports

Status: product and architecture baseline approved by the user on 2026-12-28; C0 contract groundwork, C1 content
service core (text posts/audiences/edits/deletes/idempotent creation/internal authorization/events/BFF/UI/deployment)
and C2 media pipeline (bounded image/audio/video normalization via media worker, attachments, content-origin
delivery, GC/purge) implemented 2026-12-28. Reports/moderation (C3) and feed/messaging (C4) remain staged in
[CONTENT.md](CONTENT.md); the lifecycle projection consumer is deferred.

- Separate service and database: posts, audiences, media and moderation reports belong to `services/content` with its
  own PostgreSQL store, migrations, runtime role, outbox and inbox. It never joins or writes another service's tables.
- Audiences: `public` (any active, confirmed signed-in account), `friends` (accepted friendship, no block either way)
  and `private` (author only). Mixed/group audiences and anonymous post access are not in the baseline. A block in
  either direction denies visibility for every audience, including `public`.
- Editing: the owner edits title, body and audience in place; every change increments a per-post version and emits a
  minimal update event. No edit-history storage in the baseline. Author delete is an idempotent tombstone.
- Media: up to four attachments per post of image, audio or video (at most one audio and one video) under strict
  `media-policy-v1` format/size/duration allowlists. Uploaded bytes are never served; a bounded content worker
  re-encodes to metadata-free normalized outputs (image WebP full/thumb, audio MP3, video MP4 + poster). Media is
  served from the cookie-free content origin under `/post-media/*` with opaque capability IDs and is hidden/deleted
  with its post. GIF/SVG/HTML and unlisted formats are rejected in the baseline.
- Moderation: deterministic write-time validation; any viewer who can see a post may report it with a category and
  note. Reports aggregate into per-post moderation cases reviewed by an `admin`; human decisions remove/restore/dismiss
  with append-only audit. AI triage over post text is advisory only in the baseline and never inspects media or
  autonomously removes a post.
- Authorization and consistency: live Identity eligibility checks plus the Social Graph authoritative
  relationship/block contract. Content exposes an internal batch authorization/summary endpoint; Feed must re-check
  current visibility through it at serve time, never relying solely on projections. Concurrent block/send semantics
  for messaging remain to be specified with that service.
- Lifecycle: posts by suspended/deletion-requested accounts are retained and hidden; permanent erasure remains under
  the pending cross-service erasure/retention policy. Posts never enter public profile artifacts; social UI stays in
  the trusted application.
- Integration: content events use exchange `ourspace.content` with minimal payloads and monotonic aggregate versions;
  machine-readable fixtures live under `contracts/content/events/` once implemented. Delivery order is content core
  (C1), media pipeline (C2), reports/moderation (C3), then feed and messaging (C4).
