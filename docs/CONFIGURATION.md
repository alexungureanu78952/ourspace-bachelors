# Configuration reference

Status: current for the local deployment as of 2026-12-28. This page is the central reference for service configuration, defaults and validation. See [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md) for generated local files, secrets, ports and deployment workflow.

## Loading and precedence

- Services use standard .NET configuration (JSON/environment providers). In the local deployment each container receives a generated JSON file as `OURSPACE_CONFIGURATION_FILE=/run/secrets/settings.json`; `OurSpace.Hosting.Deployment.AddDeploymentConfiguration` loads that file and then overlays environment variables. When setting a section key through an environment variable, use `__` as separator, for example `ConnectionStrings__Profiles` or `Eligibility__ClientSecret`.
- The local deployment mounts per-service `identity.json`, `bff.json`, `profiles.json` or `social-graph.json` as `settings.json`; the one-shot migration job uses `/run/secrets/migrations.json` and `/run/secrets/broker-admin.json`.
- `ASPNETCORE_ENVIRONMENT` is `LocalDocker` in containers, `Testing` in test hosts, `Development` for local development. Production-like startup rejects missing required security configuration.
- Never commit generated secrets, certificates or `.local/` data.

## Shared hosting settings

Every .NET service validates forwarded headers through:

- `Proxy:KnownProxies` (array of IP addresses): trusted reverse proxies. Locally `172.29.249.10` (the Caddy gateway).
- `Proxy:AllowedHosts` (array of host names): allowed forwarded host values.
- `Logging:LogLevel:Default` / category overrides; local generated settings use `Warning` by default and `Information` for `Microsoft.Hosting.Lifetime`.
- `AllowedHosts`: host filtering per service (`*.localhost;localhost` locally).

For Identity and BFF (and any service using persistent keys):

- `DataProtection:KeyPath`: persistent key-ring directory (for example `/var/ourspace/keys`).
- `DataProtection:Certificate` + `DataProtection:CertificatePassword`: PFX certificate encrypting key XML at rest.
- `DataProtection:PreviousCertificates` (array of PFX paths): optional decryption overlap during certificate rotation.
- Outside `Development`/`Testing`, persistent encrypted Data Protection configuration is required; startup fails otherwise.

### Broker connection settings

Used by Identity, Profiles, BFF (account lifecycle), Social Graph and Content (event publishing). Identity/Profiles/BFF bind `BrokerSettings`; Social Graph binds `SocialGraphBrokerSettings`; Content binds `ContentBrokerSettings`.

| Setting                               | Default                                                                    | Validation / notes                                 |
| ------------------------------------- | -------------------------------------------------------------------------- | -------------------------------------------------- |
| `Broker:Host`                         | `rabbitmq`                                                                 | required                                           |
| `Broker:Port`                         | `5671`                                                                     | 1–65535                                            |
| `Broker:VirtualHost`                  | `/`                                                                        | required                                           |
| `Broker:Username` / `Broker:Password` | empty                                                                      | required; per-service least-privilege broker users |
| `Broker:Tls`                          | `true`                                                                     | TLS is required outside `Testing`                  |
| `Broker:CaCertificatePath`            | empty                                                                      | required when TLS is enabled; mounted local CA     |
| `Broker:Exchange`                     | `ourspace.account-lifecycle` (or `ourspace.social-graph` for Social Graph) | required                                           |
| `Broker:RoutingKey`                   | `account.status-changed` (account lifecycle only)                          | required                                           |
| `Broker:ProfilesQueue`                | `ourspace.profiles.account-lifecycle`                                      | account lifecycle only                             |
| `Broker:BffQueue`                     | `ourspace.bff.account-lifecycle`                                           | account lifecycle only                             |
| `Broker:MaxRetries`                   | `5`                                                                        | 0–100; retry attempts before dead-letter           |
| `Broker:RetryDelayMilliseconds`       | `1000`                                                                     | 10–60000 ms                                        |
| `Broker:PrefetchCount`                | `10`                                                                       | 1–1000                                             |

Local broker topology is provisioned by the migration job: Identity publishes only `ourspace.account-lifecycle`; Social Graph publishes only `ourspace.social-graph`; Content publishes only `ourspace.content`; Profiles/BFF consume only their own queue, retry queue and dead-letter queue. The broker admin user is only in `rabbitmq.conf`/`broker-admin.json` for the broker and migration job.

### Outbox dispatch settings

Identity, Social Graph and Content bind `Outbox`:

- `Outbox:PollIntervalMilliseconds`: default `1000`, valid 10–600000.
- `Outbox:BatchSize`: default `50`, valid 1–1000.
- Social Graph and Content: `Outbox:ProcessedRetentionDays` default `30` (valid 0–3650; 0 disables pruning) and `Outbox:PruneIntervalMinutes` default `60` (valid 1–1440).

Identity dispatch is at-least-once with publisher confirms, retry metadata and `--replay-outbox`. Social Graph and Content dispatch confirmed events to their own exchanges, support `--replay-outbox`, prune dispatched rows past `ProcessedRetentionDays` in bounded batches and log the pending backlog when non-zero; see [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md) and [CONTENT.md](CONTENT.md).

## Identity

Configuration section `Identity` and `Email`:

| Setting                                                            | Required/default             | Notes                                                                                 |
| ------------------------------------------------------------------ | ---------------------------- | ------------------------------------------------------------------------------------- |
| `ConnectionStrings:Identity`                                       | required                     | service-owned PostgreSQL connection; runtime role has no migration-history writes     |
| `Identity:Issuer`                                                  | required HTTPS URL           | no query/fragment/userinfo; local `https://identity.localhost:7443`                   |
| `Identity:BffOrigin`                                               | required exact HTTPS origin  | local `https://app.localhost:7443`; OIDC redirect/logout base                         |
| `Identity:ClientSecret`                                            | ≥32 characters, distinct     | browser BFF client (`ourspace-bff`)                                                   |
| `Identity:WorkerClientSecret`                                      | ≥32 characters, distinct     | worker client (`ourspace-worker`, scope `ourspace.worker`)                            |
| `Identity:ProfilesServiceClientSecret`                             | ≥32 characters, distinct     | `ourspace-profiles-service`, eligibility scope only                                   |
| `Identity:BffServiceClientSecret`                                  | ≥32 characters, distinct     | `ourspace-bff-service`, eligibility scope only                                        |
| `Identity:SocialGraphServiceClientSecret`                          | ≥32 characters, distinct     | `ourspace-social-graph-service`, eligibility scope only                               |
| `Identity:ContentServiceClientSecret`                              | ≥32 characters, distinct     | `ourspace-content-service`, eligibility + social-graph authorization scopes           |
| `Identity:SigningCertificate` / `SigningCertificatePassword`       | required outside Development | PFX signing key; Development can use ephemeral development certificates if unset      |
| `Identity:EncryptionCertificate` / `EncryptionCertificatePassword` | required outside Development | PFX token encryption key                                                              |
| `Email:Host` / `Email:Port` / `Email:From`                         | required for email flows     | local `mailpit`, `1025`, `accounts@ourspace.test`                                     |
| `Email:UseTls`                                                     | `true`                       | STARTTLS required by default; plain SMTP restricted to Development                    |
| `Email:Username` / `Email:Password`                                | optional                     | SMTP auth                                                                             |
| `Email:CheckCertificateRevocation`                                 | `true`                       | `false` permitted only in `LocalDocker` for generated local CA                        |
| `Admin:UserIds`                                                    | empty array                  | account GUIDs granted the `admin` role at startup; role change rotates security stamp |
| `Broker:*`                                                         | see broker table             | account lifecycle publisher                                                           |
| `Outbox:*`                                                         | defaults above               | durable outbox dispatcher                                                             |

Identity behavior notes:

- OpenIddict scopes: `openid`, `profile`, `offline_access`, `ourspace.profiles`, `ourspace.worker`, `ourspace.content-worker`, `ourspace.social-graph`, `ourspace.content`, `ourspace.social-graph-authorization`, `ourspace.account-eligibility`. Browser client can request profile/social/content scopes; worker client requests `ourspace.worker` (audience `ourspace.profiles`) or `ourspace.content-worker` (audience `ourspace.content`); Profiles/BFF/Social Graph service clients only `ourspace.account-eligibility`; content service client requests `ourspace.account-eligibility` (audience `ourspace.identity`) or `ourspace.social-graph-authorization` (audience `ourspace.social-graph`), never `ourspace.content` or `ourspace.worker`.
- Access/ID tokens last 5 minutes; refresh tokens and browser/Identity sessions last 30 minutes; sliding refresh/session extension is disabled.
- Global fixed-window rate limit on public requests: 100 requests/minute per remote IP (no queue), returning 429. `/internal/*` authenticated service calls and `/health/*` are excluded. It is per identity process, not distributed.
- Identity account routes: `/account/register`, `/confirm`, `/login`, `/forgot`, `/reset`, `/delete` (GET forms and POST with antiforgery); OIDC endpoints `/connect/authorize`, `/connect/token`, `/connect/logout`; health `/health/live`, `/health/ready`. Internal account endpoints are `/internal/v1/accounts/{accountId}/eligibility?accountVersion=N` and `/internal/v1/accounts/{accountId}/status`.

## BFF

Configuration section `Bff` plus `ConnectionStrings` and `Eligibility`:

| Setting                    | Required/default                                | Notes                                                              |
| -------------------------- | ----------------------------------------------- | ------------------------------------------------------------------ |
| `ConnectionStrings:Bff`    | required                                        | BFF-owned PostgreSQL database for sessions and projections         |
| `Bff:Authority`            | required HTTPS origin                           | Identity issuer origin                                             |
| `Bff:ClientSecret`         | same ≥32-char secret as `Identity:ClientSecret` | OIDC confidential client                                           |
| `Bff:ProfilesOrigin`       | required exact HTTPS origin                     | internal Profiles API origin                                       |
| `Bff:SocialGraphOrigin`    | required exact HTTPS origin                     | internal Social Graph API origin                                   |
| `Bff:ContentServiceOrigin` | required exact HTTPS origin                     | internal Content API origin (`https://content-api.localhost:7443`) |
| `Bff:ContentOrigin`        | required exact HTTPS origin                     | preview/public artifact origin; sole allowed `frame-src`           |
| `Eligibility:Authority`    | required HTTPS origin                           | Identity issuer for service token/eligibility                      |
| `Eligibility:ClientId`     | `ourspace-bff-service`                          | validated exact client ID                                          |
| `Eligibility:ClientSecret` | ≥32 characters                                  | matching BFF service secret                                        |
| `Broker:*`                 | see broker table                                | account lifecycle consumer queue                                   |
| `DataProtection:*`         | required outside Development/Testing            | encrypted persistent session tickets                               |

BFF behavior notes: session cookie `__Host-OurSpace.Bff` is HttpOnly/Secure/SameSite=Lax; expired sessions are deleted every five minutes; deleted/maintenance failures log warnings. OIDC scopes requested: `openid profile offline_access ourspace.profiles ourspace.social-graph ourspace.content`. BFF forwards user tokens only to fixed, server-built Profiles/Social-Graph/Content paths; it never exposes access/refresh tokens to the browser. Mutations require `X-CSRF-TOKEN`; private routes enforce live eligibility and remove ineligible sessions (503 preserves the session on authority outage). Public static/asset routes are anonymous. CSP is set centrally in `Program.cs` with `frame-src` restricted to `Bff:ContentOrigin`.

## Profiles

Configuration sections `Profiles`, `Authentication`, `Eligibility`, `Preview`, `Avatars`, `Retention`, `Generation`, `Broker`:

| Setting                             | Required/default                                                 | Validation / notes                                                                     |
| ----------------------------------- | ---------------------------------------------------------------- | -------------------------------------------------------------------------------------- |
| `ConnectionStrings:Profiles`        | required                                                         | service-owned PostgreSQL connection                                                    |
| `Authentication:Authority`          | required HTTPS issuer                                            | Identity issuer                                                                        |
| `Authentication:Audience`           | `ourspace.profiles`                                              | required nonempty; user tokens must match                                              |
| `Authentication:WorkerClientId`     | `ourspace-worker`                                                | client allowed to call internal worker endpoints with `ourspace.worker` scope          |
| `Eligibility:Authority`             | required HTTPS issuer                                            | Identity issuer                                                                        |
| `Eligibility:ClientId`              | `ourspace-profiles-service`                                      | exact service client ID                                                                |
| `Eligibility:ClientSecret`          | ≥32 characters                                                   | matching Profiles service secret                                                       |
| `Preview:ContentOrigin`             | required exact HTTPS origin (Testing may use HTTP in test hosts) | no userinfo; origin serves `/preview/{token}`, `/public/profiles/{id}`, `/assets/{id}` |
| `Broker:*`                          | see broker table                                                 | account lifecycle consumer                                                             |
| `Avatars:RetentionHours`            | `24`                                                             | 1–8760 hours; unreferenced asset retention before GC                                   |
| `Avatars:IntervalMinutes`           | `60`                                                             | 1–1440 minutes; background GC interval                                                 |
| `Retention:PublishedVersionsToKeep` | `5`                                                              | 1–500                                                                                  |
| `Retention:PublishedDays`           | `7`                                                              | 1–3650 days                                                                            |
| `Retention:UnpublishedDays`         | `14`                                                             | 1–365 days                                                                             |
| `Retention:AuditDays`               | `730`                                                            | 0–3650 days (0 disables audit cleanup)                                                 |
| `Retention:IntervalMinutes`         | `60`                                                             | 5–1440 minutes; background retention interval                                          |
| `Retention:BatchSize`               | `500`                                                            | 1–5000 rows per batch; up to 10 batches per run                                        |
| `Generation:MaxModelCalls`          | `3`                                                              | 1–10                                                                                   |
| `Generation:MaxTokensPerRun`        | `60000`                                                          | 1000–1,000,000                                                                         |
| `Generation:MaxRunsPerOwnerPerDay`  | `20`                                                             | ≥1; per-owner rolling 24-hour count                                                    |

Profiles details are in [BACKEND_FOUNDATION.md](BACKEND_FOUNDATION.md); retention/cold restore behavior is documented there and in [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).

## Social Graph

Configuration sections `SocialGraph`, `Authentication`, `Eligibility`, `Broker`, `Outbox`:

| Setting                                                                         | Required/default                | Validation / notes                                                           |
| ------------------------------------------------------------------------------- | ------------------------------- | ---------------------------------------------------------------------------- |
| `ConnectionStrings:SocialGraph`                                                 | required                        | service-owned PostgreSQL database (`ourspace_social_graph` locally)          |
| `Authentication:Authority`                                                      | required HTTPS URL              | Identity issuer                                                              |
| `Authentication:Audience`                                                       | `ourspace.social-graph`         | must equal `ourspace.social-graph`                                           |
| `Eligibility:Authority`                                                         | required HTTPS URL              | Identity issuer                                                              |
| `Eligibility:ClientId`                                                          | `ourspace-social-graph-service` | must equal this service client ID                                            |
| `Eligibility:ClientSecret`                                                      | ≥32 characters                  | matching social-graph service secret                                         |
| `Broker:Host/Port/VirtualHost/Username/Password/Tls/CaCertificatePath/Exchange` | local as generated              | TLS required outside Testing; `Exchange` defaults to `ourspace.social-graph` |
| `Outbox:PollIntervalMilliseconds`                                               | `1000`                          | 10–600000                                                                    |
| `Outbox:BatchSize`                                                              | `50`                            | 1–1000                                                                       |
| `Outbox:ProcessedRetentionDays`                                                 | `30`                            | 0–3650; 0 disables pruning of dispatched rows                                |
| `Outbox:PruneIntervalMinutes`                                                   | `60`                            | 1–1440; also logs pending backlog when non-zero                              |

Social Graph routes/events are in [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md). Its broker user can publish only `ourspace.social-graph`; no consumer queues exist yet. Internal service callers use audience `ourspace.social-graph` plus scope `ourspace.social-graph-authorization`; reserved service clients are `ourspace-content-service`, `ourspace-feed-service` and `ourspace-messaging-service` (Identity client registration is added with each service).

## Content

Configuration sections `Content` (`ConnectionStrings:Content`), `Authentication`, `Eligibility`, `SocialGraph`, `Broker`, `Outbox`:

| Setting                                                                         | Required/default            | Validation / notes                                                         |
| ------------------------------------------------------------------------------- | --------------------------- | -------------------------------------------------------------------------- |
| `ConnectionStrings:Content`                                                     | required                    | service-owned PostgreSQL database (`ourspace_content` locally, port 15436) |
| `Authentication:Authority`                                                      | required HTTPS issuer       | Identity issuer                                                            |
| `Authentication:Audience`                                                       | `ourspace.content`          | must equal `ourspace.content`                                              |
| `Eligibility:Authority`                                                         | required HTTPS issuer       | Identity issuer for live eligibility/status checks                         |
| `Eligibility:ClientId`                                                          | `ourspace-content-service`  | must equal this service client ID                                          |
| `Eligibility:ClientSecret`                                                      | ≥32 characters              | matching content service client secret                                     |
| `SocialGraph:Authority`                                                         | required HTTPS issuer       | Identity issuer used for the content service client-credentials token      |
| `SocialGraph:Origin`                                                            | required exact HTTPS origin | Social Graph API origin (`https://social-graph.localhost:7443`)            |
| `SocialGraph:ClientId`                                                          | `ourspace-content-service`  | must equal this service client ID                                          |
| `SocialGraph:ClientSecret`                                                      | ≥32 characters              | matching content service client secret                                     |
| `Broker:Host/Port/VirtualHost/Username/Password/Tls/CaCertificatePath/Exchange` | local as generated          | TLS required outside Testing; `Exchange` defaults to `ourspace.content`    |
| `Outbox:PollIntervalMilliseconds` / `Outbox:BatchSize`                          | `1000` / `50`               | 10–600000 ms / 1–1000                                                      |
| `Outbox:ProcessedRetentionDays` / `Outbox:PruneIntervalMinutes`                 | `30` / `60`                 | 0–3650 days (0 disables pruning) / 1–1440 minutes                          |
| `Media:RetentionHours` / `Media:IntervalMinutes`                                | `24` / `60`                 | 1–8760 hours / 1–1440 minutes; GC of purged and unattached media           |

Content routes/events are in [CONTENT.md](CONTENT.md). Its broker user can publish only `ourspace.content`; no consumer queues exist yet. Internal `POST /internal/v1/content/posts/authorize` is a service-only contract using reserved service clients and scope `ourspace.content-feed`; media worker endpoints under `/internal/v1/media-jobs` use client `ourspace-worker` with scope `ourspace.content-worker`; browser tokens are refused.

## Node workers

`runtime/worker` runs as one image with `WORKER_MODE` selecting behavior:

- `WORKER_MODE`: `build` (default), `generation`, `moderation`, `assets` or `media`. Any other value fails startup.
- `WORKER_IDENTITY_ORIGIN`: exact HTTPS origin; token endpoint is `<origin>/connect/token`.
- `WORKER_PROFILES_ORIGIN`: exact HTTPS origin for Profiles internal API (non-media modes).
- `WORKER_CONTENT_ORIGIN`: exact HTTPS origin for Content internal API (`media` mode only; local `https://content-api.localhost:7443`).
- `WORKER_CLIENT_SECRET_FILE`: required path whose content is the worker client secret (never passed in the process environment).
- `WORKER_CLIENT_ID`: default `ourspace-worker`.
- `WORKER_ID`: default hostname; identifies build worker claims.
- `WORKER_FRAMING_ORIGIN`: required exact HTTPS origin for build-mode artifact framing (local `https://app.localhost:7443`); not required by generation/moderation/assets/media modes.
- `WORKER_FFMPEG_PATH` / `WORKER_FFPROBE_PATH`: optional overrides for media-mode ffmpeg/ffprobe binaries (default `ffmpeg`/`ffprobe`; the worker image and CI install ffmpeg).

Worker roles: `build` uses the internal-only Docker network and cannot reach the internet; `generation` and `moderation` need provider access and use `llm.env`; `assets` decodes/re-encodes avatars without provider access using the `ourspace.worker` scope; `media` normalizes post images/audio/video with sharp + ffmpeg on the internal-only worker network using the `ourspace.content-worker` scope (separate token audience `ourspace.content`). Generation/moderation provider configuration (`runtime/worker/src/llm/config.ts`):

- `LLM_PROVIDER`: `none`/empty (disabled), `anthropic`, or `openai-compatible`.
- `LLM_API_KEY_FILE`: path to the provider key; required for Anthropic, optional for local OpenAI-compatible servers.
- `LLM_MODEL`: required for OpenAI-compatible; Anthropic default `claude-opus-5-5`.
- `LLM_BASE_URL`: required for OpenAI-compatible; HTTPS unless local/loopback/host.docker.internal; optional override for Anthropic.
- `LLM_TIMEOUT_MS`: per-call timeout, default `90000`.
- `LLM_STRUCTURED_OUTPUT`: `json_schema` (default), `json_object`, or `none`.
- `LLM_MAX_TOKENS_PARAM`: `max_tokens` (default) or `max_completion_tokens`.
- `LLM_JSON_STRICT`: on by default; `off` disables strict schema JSON (needed for optional-field document schemas).
- `LLM_EFFORT`: Anthropic `low`/`medium`/`high`/`xhigh`/`max`.
- `LLM_FALLBACKS`: Anthropic `default` (server-side refusal fallback) or `off`.
- `GENERATION_TARGET`: `document` (default) or `code`.

See [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md) for the local `llm.env` template and container modes.
