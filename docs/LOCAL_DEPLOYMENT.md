# Local Docker deployment

This deploys the current identity, BFF, profiles, social-graph and content services (plus the bounded build/generation/moderation/assets/media Node workers) on your machine. It does not publish the platform online; the statically exported trusted Next.js interface is embedded in the BFF image.

## Start and use

Requirements: Docker Engine using Linux containers, Docker Compose, .NET 10 SDK (10.0.204 or a compatible newer feature band), Node 24 and npm dependencies installed.

```powershell
npm ci --ignore-scripts
npm run local:up
npm run local:status
```

Startup generates random passwords, client credentials, a local CA and separate protocol/Data Protection certificates under ignored .local/deployment/. Initialization is idempotent; existing credentials are retained. The app images are built from source. A one-shot migration container applies each service's migrations before application startup and grants limited runtime roles.

The BFF image embeds the statically exported frontend (frontend/out), so rebuilding after only frontend changes still requires rebuilding that image:

```powershell
npm run local:rebuild bff
```

Without it, https://app.localhost:7443 keeps serving the frontend from the previous image.

The worker and generator images embed the document schema/validator and the LLM prompts. After changing `runtime/`, rebuild those images too:

```powershell
npm run local:rebuild worker generator
```

Otherwise the editor can apply a style whose schema value (for example a `pattern` background) is rejected by the older build worker.

`local:rebuild` recreates only the named application services and does not run the migration job. After schema changes, run `npm run local:up` so the rebuilt migration image applies them before services start.

- Application/BFF: https://app.localhost:7443
- Accounts/registration: https://identity.localhost:7443/account/register
- Local mailbox: http://localhost:8025
- Profiles readiness: https://profiles.localhost:7443/health/ready
- Social graph readiness: https://social-graph.localhost:7443/health/ready (also used internally by the BFF)
- Content API readiness: https://content-api.localhost:7443/health/ready (also used internally by the BFF)
- Post media origin path: https://content.localhost:7443/post-media/{mediaId}/{variant} (processed media only; no cookies)
- Preview content origin: https://content.localhost:7443/preview/{token} (serves only sandboxed previews)

The .localhost names resolve to loopback in the browser; Docker aliases resolve those same names to the HTTPS gateway inside the deployment. No hosts-file edit is required. Gateway and mailbox ports bind only to loopback. Database ports 15432/15433/15434/15435/15436 also bind only loopback for developer tooling. The fixed private Docker subnet is 172.29.249.0/24; dynamic container addresses use `ip_range` 172.29.249.128/25 so they cannot collide with the gateway's fixed trusted-proxy address 172.29.249.10. Change both Compose and the generated trusted-proxy configuration if that subnet conflicts with another local network. Settings/defaults for every service are in [CONFIGURATION.md](CONFIGURATION.md); every route, including the trusted UI pages, is in [FRONTEND.md](FRONTEND.md) and [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).

The build worker runs on an internal-only Docker network whose single peer is the gateway, so it has no outbound internet access. It authenticates with a client-credentials secret generated into .local/deployment/worker-client-secret. Profiles, the BFF, social graph and content use separate client-credentials secrets generated into .local/deployment/profiles-service-client-secret, bff-service-client-secret, social-graph-service-client-secret and content-service-client-secret (wired into their mounted JSON settings) for Identity's internal account-eligibility/status contracts and the content-to-social-graph authorization contract. The media worker shares the worker client secret but requests a separate `ourspace.content-worker` scope with audience `ourspace.content`. Upgrading an existing deployment is additive: initialize adds missing service and RabbitMQ secrets, broker/admin configuration, social-graph/content database/config/secrets and account-lifecycle/social-graph/content settings, and reissues the TLS certificate from the existing local CA when content.localhost, content-api.localhost, rabbitmq or social-graph.localhost is missing. Existing passwords, keys and the CA are never regenerated.

RabbitMQ uses the pinned `rabbitmq:4.2-management-alpine` image with persistent `rabbitmq-data` storage, TLS on port 5671 using the generated local CA/certificate (plain AMQP is disabled), and no host-published broker port. The broker administration password is only in the ignored rabbitmq.conf and broker-admin.json secrets mounted for the broker and one-shot migration job; runnable application settings contain only per-service credentials. The migration job provisions separate users and least-privilege permissions: Identity can publish only the `ourspace.account-lifecycle` exchange, the social-graph service only `ourspace.social-graph`, the content service only `ourspace.content`, while Profiles and BFF can access only their own durable queue, retry queue and dead-letter queue, and bindings/topology are created by the admin job. Backend tests also start a disposable pinned RabbitMQ container through scripts/test-backend-local.ps1, or the equivalent CI job step.

After pulling changes that add Identity/Profiles/BFF configuration, run `npm run local:up` (which applies the additive local configuration upgrade) or `dotnet run --project tools/OurSpace.Deployment -- initialize` before rebuilding the services.

Caddy terminates HTTPS and forwards to unexposed HTTP services on the private Docker network. Only its explicit IP is trusted for forwarded scheme/client-IP headers. Access logging is disabled to keep authorization codes, state and email tokens out of request logs.

Mailpit captures actual SMTP messages and does not forward them externally. The identity adapter requires STARTTLS, validates the local certificate and retains mandatory confirmation. The generated private CA has no revocation-list service, so Email:CheckCertificateRevocation=false is approved only in the LocalDocker environment. Production startup rejects that setting; SMTP hostname and CA-chain validation stay enabled. Read the confirmation/reset links in the mailbox.

## Live demo

1. Register at the accounts URL and open the confirmation email in Mailpit. Follow the link and press Continue.
2. Open the application and sign in. Enter a display name and optional handle on Create a private profile, then create it; the app redirects to `/profile` (the owner dashboard).
3. Use `/edit` for profile-data-v2 content (sections, lists, facts, links, avatar) and `/editor` for the visual editor/live preview; “Design code” opens `/design`. Saving creates immutable revisions/builds; publish from `/profile` after validation/moderation, then open `/p/{handle}` for the anonymous public page.
4. Top-bar navigation is only the menu button; the account drawer contains Profile, Friends, Moderation (when admin), Appearance, Language (EN/RO), Delete account and Sign out.
5. Open Friends from the account drawer to search people by display name or username (`@handle`), add/accept/decline/cancel requests, manage friends and block/unblock with inline confirmation. Lists show display names/`@handles`/avatars when available; see [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md).
6. Password recovery is available from the signed-out page, with its email captured in Mailpit. The account drawer's Delete account link opens Identity's password-confirmed, CSRF-protected self-service deletion page; requesting deletion signs out and hides the profile.
7. Administrators configured through `Admin:UserIds` see Moderation and can decide pending human reviews, appeals and artifact revocations.

Operator suspend/reactivate commands use the Identity-owned lifecycle service with expected-version checks (run them with the local compose deployment):

```powershell
docker compose -f infra/compose.yml run --rm --no-deps identity --suspend-account ACCOUNT_GUID --expected-version 1
docker compose -f infra/compose.yml run --rm --no-deps identity --reactivate-account ACCOUNT_GUID --expected-version 2
```

A stale version, terminal deletion-requested account or missing account exits non-zero with a clear error; repeating the already-applied state reports `changed=false`. Exact CLI usage/exit codes and event/broker wire contract are in [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md). Self-service deletion and account forms remain Identity-owned HTML forms with server-side authentication, ownership, antiforgery and password confirmation; the trusted Next.js UI is served by the BFF, and generated profile pages remain separate sandboxed artifacts.

## Enabling AI generation

The generator service is disabled until a provider is configured. Initialize creates two files in .local/deployment:

1. Put the API key, and nothing else, in llm-api-key.
2. Edit llm.env: set LLM_PROVIDER and uncomment the matching block. For Anthropic, LLM_PROVIDER=anthropic and LLM_API_KEY_FILE=/run/secrets/llm-api-key; LLM_MODEL defaults to claude-opus-5-5. For an OpenAI-compatible API, also set LLM_BASE_URL and LLM_MODEL. A local Ollama server needs no key: LLM_BASE_URL=http://host.docker.internal:11434/v1.

   OpenCode Go with DeepSeek V4.1 Flash uses the Go personal API key and the Go gateway:

   ```dotenv
   LLM_PROVIDER=openai-compatible
   LLM_API_KEY_FILE=/run/secrets/llm-api-key
   LLM_BASE_URL=https://opencode.ai/inference/go/openai/v1
   LLM_MODEL=deepseek-v4.1-flash
   LLM_STRUCTURED_OUTPUT=json_object
   GENERATION_TARGET=document
   ```

   `GENERATION_TARGET=document` (the default) makes the generator produce profile-document-v1 JSON that the visual editor can open. Set it to `code` only to compare the older JSX target. With `json_schema` mode, set `LLM_JSON_STRICT=off` because the document schema has optional fields. Go requests carry `x-opencode-session` derived from the generation run id, so usage is attributed to a conversation.

3. Run docker compose -f infra/compose.yml up -d --force-recreate generator. Its log reports the provider and model, or the configuration error.

The same variables drive npm run benchmark (for example, set LLM_API_KEY_FILE=.local/deployment/llm-api-key in the shell). Without --yes it only prints the worst-case number of calls. Reports are written to .local/benchmarks; add `--semantic` to run the separate LLM-judged rubric (styleAccuracy, layoutFit, readability, briefAdherence) after each successful scenario.

The separate moderator service uses the same provider configuration. It is the primary moderator: approval publishes the page, and only rejected pages reach a human.

Human decisions require the `admin` role. Add the account IDs that should receive it to `.local/deployment/identity.json`:

```json
"Admin": { "UserIds": ["00000000-0000-0000-0000-000000000000"] }
```

The identity service creates the role on startup and grants it to those accounts. A changed role assignment rotates the account's security stamp, so sign out and back in. Administrators see a Moderation link and handle AI failures and owner appeals. Empty means nobody can decide appeals. Recreate the identity service after editing the file.

## Browser certificate trust

The local CA is intentionally not installed in your operating system automatically. To trust it for your own Windows account, review .local/deployment/ca.crt and optionally run:

```powershell
certutil -user -addstore Root .local/deployment/ca.crt
```

This grants browser trust to certificates issued by that local CA. Keep its private key private. Without importing it, your browser displays a local-certificate warning. The automated browser test accepts only its local test environment's untrusted HTTPS chain; the .NET services and SMTP adapter validate certificates normally using the mounted CA. No certificate-validation bypass exists in application code.

## Persistence and security configuration

Each database has its own volume and owner/migration credentials. Running apps use separate non-superuser roles with data privileges, no schema creation and no migration-history writes. Owner credentials are mounted only into the migration job and corresponding database. Secrets are mounted as per-service files rather than baked into images.

Identity and BFF have separate persistent key-ring volumes, application names and encryption certificates. Key XML is encrypted at rest. Container recreation retains cookies, confirmation/reset tokens and encrypted session tickets. Losing either the key ring or its certificate can invalidate sessions and outstanding account links. Back them up together.

Application containers run as the non-root app user with read-only root filesystems, dropped capabilities and temporary /tmp filesystems. Images are pinned by digest. The Docker SDK is 10.0.402; the host baseline allows compatible .NET 10 feature-band roll-forward.

The BFF deletes expired session rows every five minutes. Identity uses OpenIddict's pruning APIs hourly for eligible records older than one day. Cleanup failures log a generic warning and retry at the next interval; expired credentials remain rejected even before physical deletion.

Health checks run against service-owned database readiness; Compose waits for dependencies and successful migration completion. These checks are availability probes, not a complete security or migration audit. Application logs and gateway logs are bounded; inspect failures with docker compose -f infra/compose.yml logs --tail 100 SERVICE. Avoid enabling verbose protocol, SQL-parameter or request-body logging.

## Verify the deployment

```powershell
npm run test:deployment
```

Install a Playwright browser first if necessary: Windows uses Edge; Linux uses npx playwright install --with-deps chromium. The scenario creates uniquely named local test accounts and messages. It verifies real SMTP confirmation/reset, HTTPS redirects, CSRF, JWT-backed profile operations, logout, and session/confirmation survival across forced container recreation. It also verifies RabbitMQ TLS listeners, least-privilege permissions, queue consumers and live account-lifecycle event propagation through the Identity outbox into both Profiles and BFF projections, exercises `/friends` search/request/block/unblock through the BFF with live Identity eligibility and the `ourspace.social-graph` exchange, and inspects persisted key encryption and runtime-role privilege flags. No test-only endpoint or fake login is deployed.

The separate npm run check and backend gate remain required; the Docker smoke test complements them. CI runs the Docker deployment and restore verification in a dedicated job.

## Backup, restore verification and stopping

```powershell
npm run local:backup
npm run local:verify-backup -- .local/backups/BACKUP_DIRECTORY
npm run local:stop
```

Backup format version 4 briefly stops the five application services and RabbitMQ, dumps their databases, archives both key-ring volumes and the RabbitMQ data volume, and copies the required ignored secrets/certificates into a timestamped directory. It restarts RabbitMQ and applications in a finally block. These are sensitive local development backups, not encrypted off-machine archives; protect the directory and do not commit it. Mailpit messages are disposable and excluded.

Restore verification creates randomly named scratch databases, restores each of the five dumps, queries the main service table (including content `Posts`), verifies the RabbitMQ archive contains broker state, and drops only those scratch databases. Existing service databases are untouched. This proves the database dumps restore; a complete lost-host recovery also requires restoring the matching key archives, RabbitMQ data volume and secrets. Backups created before version 4 (including version-3 backups without content state) are rejected by the current verifier.

For actual recovery, stop applications and RabbitMQ, restore secrets from the chosen backup, restore each dump to its matching empty service database using pg_restore, restore the corresponding key tar archive to its named key volume, and restore `rabbitmq-data.tar.gz` to the `ourspace-local_rabbitmq-data` volume before starting services. Restoring only the databases is not a complete recovery because outbox rows marked dispatched may not exist in a lost broker volume. If the broker volume must be rebuilt, replay retained Identity outbox events with `docker compose -f infra/compose.yml run --rm --no-deps identity --replay-outbox`, Social Graph events with `docker compose -f infra/compose.yml run --rm --no-deps social-graph --replay-outbox` and Content events with `docker compose -f infra/compose.yml run --rm --no-deps content --replay-outbox` after clearing any stale consumer projections/inboxes that need rebuilding; consumers deduplicate event IDs and reject stale versions. Social Graph and Content also prune dispatched outbox rows after `Outbox:ProcessedRetentionDays` (default 30) and log pending backlog periodically. Never mix snapshots from different backup directories. Review commands against the intended local project before replacing any existing volume or database.

Stopping retains volumes. Do not use down -v as a routine shutdown: it deletes local data and keys. Certificate lifetime is one year (local CA two years); preserve old decryption keys during rotation. Data Protection supports PreviousCertificates for decryption overlap using the configured certificate password. Protocol signing/encryption rotation and internet deployment require their own reviewed key-overlap procedure.

## Scope before internet deployment

This is a single-machine local deployment. Public hosting still needs real DNS/TLS, an SMTP delivery provider, external secret/backup storage and recovery drills, alerting, capacity tests, and distributed abuse controls if replicated. Current fixed-window limits are per identity process. Email sends are synchronous: failures surface as failed requests and users can retry registration/recovery; durable email delivery is separate work. No production hosting was configured or claimed.

Implementation references: [ASP.NET Core Data Protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0), [trusted forwarded headers](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0), [Mailpit SMTP configuration](https://mailpit.axllent.org/docs/configuration/smtp/).

## Verification record

The content service C1 wiring (content-db, content service, `content-api.localhost`, `ourspace.content` exchange,
content-service-client-secret and backup format version 4) and C2 media pipeline (`media` worker service on the
internal worker network, ffmpeg in the worker image, `/post-media/*` on the content origin, worker
`ourspace.content-worker` scope) were added 2026-12-28 and are covered by backend build, unit/integration tests,
runtime worker tests (image tests locally; audio/video tests require ffmpeg and run in CI) and frontend build; the
full Docker deployment/browser scenario was not re-run in that change. Historical verification of the prior
four-service deployment:

Verified locally on 2026-12-17 after adding the social-graph service:

- `npm run local:up` applied the additive upgrade (preserving existing secrets/keys/CA), migrated four databases, provisioned the social-graph broker user/exchange and all services became healthy.
- Backend gate: **80 unit + 84 integration tests** passed with locked restore/audit, warning-free analyzer build and formatting.
- Runtime/frontend gate: **108 unit + 31 spike + 2 browser tests**, typecheck, ESLint, Prettier, schema drift and Next.js static build passed.
- `npm run test:deployment` passed with Chrome: real SMTP/STARTTLS, BFF/Identity container recreation, profile/editor/a11y flow, `/friends` people search (display name and `@handle`) plus enriched relationship lists, inline block confirmation, UI/BFF/live eligibility/outbox/RabbitMQ exchange, TLS permissions, lifecycle operations, self-service deletion, encrypted persistent keys and limited runtime roles.
- `npm run local:backup` created version-3 backup `.local/backups/2026-12-17T18-14-37.039Z` (sensitive local test data); `npm run local:verify-backup` restored and queried all four database dumps in scratch databases and verified the RabbitMQ archive. Running databases were untouched.

Verified locally on 2026-11-22 after a backup: the additive upgrade left all existing secrets byte-identical, migrations applied, and all services including the worker became healthy. A seeded build job was claimed and built by the containerized worker and accepted by Profiles. The preview was served from the content origin with the runtime CSP and no cookies, while the Profiles origin and other content paths returned 404. The worker could not reach the internet. The browser scenario was not re-run: no Edge or Playwright Chromium was installed.

Also verified on 2026-11-22: with the generator pointed at a fake OpenAI-compatible server, a seeded generation run went through generate, a build rejected for a :hover selector, a repair that received the rejected CSS and the CSS_SELECTOR finding, and a successful build. Revisions recorded ai then repair with parent provenance, and usage was recorded per step. With LLM_PROVIDER=none the generator idles without restarting.

Known local issue (2026-11-22): with Docker 29.9 on Windows, docker compose up --build (buildx bake) asks for an fs.read entitlement for infra/Dockerfile even though it is inside the build context, so npm run local:up fails at the build step. Workaround used: build each image with docker build -t ourspace-local-<service> -f <Dockerfile> . from the repository root, then docker compose -f infra/compose.yml up -d --no-build --wait.

Verified locally on 2026-10-20: all services healthy, migration job exited successfully, full Docker browser scenario passed with actual STARTTLS email, confirmation links and BFF sessions survived forced container recreation, persisted key XML was encrypted, and runtime roles had no superuser/database/role creation flags. The backend gate passed 23 tests with zero build warnings; the runtime gate passed 77 tests. Database backups restored successfully into isolated scratch databases. Public SMTP delivery, internet hosting, key rotation and lost-host recovery have not been exercised.
