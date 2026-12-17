# Authentication and browser sessions

The approved implementation uses ASP.NET Core Identity for accounts, OpenIddict for OpenID Connect, and a dedicated ASP.NET Core backend for frontend (BFF) for browser sessions. The trusted Next.js static interface (`frontend/`) is served by the BFF and uses the same server-side session; Identity account forms remain server-rendered HTML forms. See [FRONTEND.md](FRONTEND.md) for UI routes/localization and [CONFIGURATION.md](CONFIGURATION.md) for every setting/default.

## Ownership and testability

Identity owns accounts, password hashes, confirmation/reset tokens, lifecycle status/version and protocol grants in its PostgreSQL database. The BFF owns encrypted session tickets plus account-status/session-version projections in a separate PostgreSQL database. Profiles and the Social Graph service validate signed access tokens independently, enforce live eligibility and own their databases/authorization rules. Generated profile artifacts receive no credentials and cannot call these APIs.

The browser receives a Secure, HttpOnly session cookie (`__Host-OurSpace.Bff`) containing a protected session reference. Access and refresh tokens stay in the BFF database, protected with ASP.NET Core Data Protection. Only explicitly implemented fixed Profiles/Social-Graph routes are forwarded; the BFF never accepts arbitrary upstream URLs. See [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md) for the route surface.

Tests replace email delivery through IAccountEmailSender, and use test-only HTTP transports and signing keys. The browser scenario still runs real account policies, OpenIddict, cookie/CSRF middleware, PostgreSQL and JWT validation. Existing focused tests can inject a current user or test authentication without changing production security.

## Account and session policy

- Public email/password registration; unique email and confirmed email required before sign-in. Passwords use Identity hashing and require 12–128 characters with upper/lowercase letters, a digit and a symbol. Five failed sign-ins lock the account for 15 minutes; reset/unlock clears lockout and failed attempts.
- Confirmation and reset links display forms; POST applies them with antiforgery validation. Registration and recovery return generic eligibility messages.
- Authorization Code flow requires PKCE; the confidential browser client `ourspace-bff` has exact callback/logout URIs. Established middleware validates state, nonce and protocol tokens. Identity also supports refresh_token and client_credentials grants; worker/service clients are separate confidential clients with restricted scopes.
- Access/ID tokens last 5 minutes; Identity cookie, BFF session and refresh token last 30 minutes; sliding session/refresh extension is disabled. Tokens carry `ourspace:account_version`; user-subject tokens are GUID account IDs and never client credentials.
- Refresh locks the server session row in PostgreSQL so concurrent replicas use the latest refresh token; failed refresh removes that session. BFF session maintenance removes expired rows every 5 minutes; Identity prunes eligible OpenIddict records hourly (older than one day).
- Every private BFF route and private Profiles/Social-Graph operation checks live account eligibility and the captured account version against Identity's internal endpoint (`/internal/v1/accounts/{id}/eligibility?accountVersion=N`, or `/status` for social-graph targets). Suspended, deletion-requested, unconfirmed, missing or stale-version accounts receive 401; the BFF also removes that server session so reactivation requires fresh sign-in. If the authority is unavailable, requests return 503 without granting access or deleting an otherwise-valid BFF session.
- Password reset changes the Identity security stamp, clears lockout/failed attempts and revokes protocol grants. Existing BFF sessions stop obtaining tokens at renewal; already-issued access tokens can remain valid for 5 minutes plus the API's 30-second clock skew (not immediate global termination).
- BFF logout removes the local server session, then asks Identity to confirm logout. Confirmation signs out the Identity cookie and revokes the account's protocol grants; other browser sessions lose renewal access while existing access tokens keep bounded validity.
- Account suspension/reactivation operator commands and self-service deletion are Identity-owned commands that rotate the security stamp and revoke protocol grants in the same transaction as the account state/version change. Self-service deletion requires Identity sign-in, CSRF protection and password confirmation. See [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md) for exact CLI/status/event contracts and pending erasure policy.
- Identity and BFF forms require antiforgery tokens; BFF JSON mutations use `X-CSRF-TOKEN` from `/bff/csrf`. The protocol token endpoint uses client/protocol validation rather than browser antiforgery. Identity applies a public per-IP fixed limit of 100 requests/minute (429, no queue); `/internal/*` service-eligibility calls and `/health/*` are excluded so normal private UI traffic cannot cause internal 503 outages. The limit is per process and not distributed.
- Identity account forms support English/Romanian locale selection (`?locale=`/`ui_locales`); the frontend sends its locale cookie through the OIDC redirect. See [FRONTEND.md](FRONTEND.md).

## Local configuration

Use separate HTTPS origins for Identity, BFF, Profiles, Social Graph and the content/preview origin (local Docker uses `https://identity.localhost:7443`, `https://app.localhost:7443`, `https://profiles.localhost:7443`, `https://social-graph.localhost:7443` and `https://content.localhost:7443`). For direct `dotnet run` development, trust the ASP.NET development certificate (`dotnet dev-certs https --trust`), set `ASPNETCORE_ENVIRONMENT=Development` in each terminal and use distinct localhost ports. Development certificates/keys must never be production credentials.

The complete settings/defaults reference is [CONFIGURATION.md](CONFIGURATION.md). Apply each service's migrations before startup, with its `ConnectionStrings__Identity`, `ConnectionStrings__Bff`, `ConnectionStrings__Profiles` or `ConnectionStrings__SocialGraph` variable set:

```powershell
dotnet tool restore
dotnet ef database update --project services/identity/src/OurSpace.Identity.Infrastructure
dotnet ef database update --project services/bff/src/OurSpace.Bff.Infrastructure
dotnet ef database update --project services/profiles/src/OurSpace.Profiles.Infrastructure
dotnet ef database update --project services/social-graph/src/OurSpace.SocialGraph.Infrastructure
```

Identity requires `ConnectionStrings:Identity`, `Identity:Issuer`, `Identity:BffOrigin`, five distinct ≥32-char client secrets (`ClientSecret`, `WorkerClientSecret`, `ProfilesServiceClientSecret`, `BffServiceClientSecret`, `SocialGraphServiceClientSecret`), signing/encryption certificates outside Development, `Email:*` and optional `Admin:UserIds`. BFF requires `ConnectionStrings:Bff`, `Bff:Authority`, `Bff:ClientSecret`, `Bff:ProfilesOrigin`, `Bff:SocialGraphOrigin`, `Bff:ContentOrigin`, `Eligibility:*`, `Broker:*` and Data Protection. Profiles requires `ConnectionStrings:Profiles`, `Authentication:*`, `Eligibility:*`, `Preview:ContentOrigin`, `Broker:*`, `Avatars:*`, `Retention:*` and `Generation:*`. Social Graph requires `ConnectionStrings:SocialGraph`, `Authentication:*`, `Eligibility:*`, `Broker:*` and `Outbox:*`. Local Docker supplies the generated values; see [CONFIGURATION.md](CONFIGURATION.md) for field meanings, defaults and validation.

Start each service in its configured terminal using `dotnet run --project services/identity/src/OurSpace.Identity.Api --urls https://localhost:7101`, and the corresponding BFF/Profiles/Social-Graph projects and ports. Open Identity `/account/register`, confirm through the local mailbox, then open BFF `/bff/login`. The BFF serves the trusted frontend; JSON routes live under `/bff/profiles...` and `/bff/social-graph...` as listed in [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md).

The complete local Docker deployment now includes the HTTPS gateway, real SMTP capture, separate databases, generated credentials/certificates, encrypted persistent key rings, explicit migrations, runtime database roles, cleanup and backup/restore tooling. Follow [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md).

Outside Development/Testing, encrypted persistent Data Protection configuration is required at startup. For host deployment configure DataProtection__KeyPath, DataProtection__Certificate and its CertificatePassword along with the protocol certificates. Local Docker supplies these via mounted configuration secrets. Public hosting, real SMTP delivery, distributed abuse controls and capacity/recovery exercises remain separate operational work.

## Validation evidence

Latest verified 2026-12-17 with PostgreSQL 18, disposable RabbitMQ and headless Chrome/Chromium over HTTPS:

- Backend gate: **80 unit + 84 integration tests**, locked restore/dependency audit, warning-free analyzer build, formatting and real broker/PostgreSQL tests.
- Runtime gate: **108 unit/contract tests + 31 spike tests + 2 browser isolation tests**, plus typecheck, ESLint, Prettier, schema drift and `npm run build`.
- The authentication browser scenario covers registration, rejection before confirmation, confirmation/reset-link replay rejection, real login, CSRF rejection, unsafe return-URL rejection, profile creation/owner matching through real JWT validation, concurrent renewal, password reset, failed renewal after reset, old-password rejection, new-password login, logout and cookie replay rejection; an invalid callback state is rejected. It does not independently test every nonce/PKCE/redirect/lockout variant.
- The server decrypts the captured browser cookie and verifies neither access nor refresh tokens are serialized inside it. PostgreSQL tests check encrypted session payloads, expiration and refusal to recreate a removed session through renewal.
- Docker browser scenario verifies live SMTP/STARTTLS through Mailpit, BFF/browser session survival across container recreation, CSRF, editor/a11y, social graph, operator suspend/reactivate, old-session replay rejection, self-service deletion, RabbitMQ TLS/permissions/projections, encrypted key rings, runtime DB roles and backup/restore.

Tests replace email delivery through `IAccountEmailSender` and use test-only signing keys/transports in test hosts only; production code has no fake-login or bypass switch. The focused backend browser test uses a captured sender; the Docker scenario uses actual SMTP/Mailpit. See [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md) for deployment evidence and limits.
