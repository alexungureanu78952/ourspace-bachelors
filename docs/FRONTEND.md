# Trusted web frontend

Status: implemented through 2026-12-28. This document describes the browser application embedded in the BFF. Generated profile artifacts are separate, sandboxed documents and are covered by [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md) and [RUNTIME_V1_CONTRACT.md](RUNTIME_V1_CONTRACT.md).

## Build and delivery

- Source: `frontend/` (Next.js App Router with React 19 and static export).
- Build: `npm ci --ignore-scripts` then `npm run build` inside `frontend/`; output is `frontend/out/`.
- Delivery: `infra/Dockerfile.bff` builds the static export and copies it into the BFF image's `wwwroot/`. Rebuild the BFF after frontend-only changes: `npm run local:rebuild bff`.
- Routing: the BFF serves static files first and uses `MapFallback` to serve `<first-segment>.html` (for example `profile.html`, `friends.html`, `p.html`) or `index.html`. No frontend server is run separately.
- `frontend/next.config.ts` sets `output: 'export'` and `images.unoptimized`, and resolves `runtime/` TypeScript `.js` import specifiers for the browser bundle.
- The browser only calls same-origin `/bff/...` routes (plus anonymous asset/profile routes). Access and refresh tokens remain server-side in the BFF session store; generated iframe documents receive no application credentials.

## Source organization

- `frontend/app/**/page.tsx` are thin route wrappers exporting the feature page; `frontend/app/layout.tsx` loads shared providers and the global stylesheet.
- Feature slices live under `frontend/features/<slice>/` (`account`, `home`, `onboarding`, `profile`, `content`, `editor`, `design`, `moderation`, `friends`, `posts`, `public-profile`). Each owns its page, sections/components, hooks/model, feature API calls (`api.ts`) and EN/RO messages (`messages.ts`) where applicable.
- `frontend/shared/api` contains the fetch/CSRF/auth core and cross-feature profile/revision calls; `frontend/shared/i18n` composes per-slice message modules; `frontend/shared/components`, `shared/generation` and `shared/theme` hold reusable UI primitives, generation controls and theme providers.
- See [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md) for the full slice map.

## Page routes

| Route                                         | Audience                          | Purpose                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| --------------------------------------------- | --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `/`                                           | Public                            | Landing page when signed out; redirects signed-in users to `/profile`.                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| `/create`                                     | Authenticated                     | Create the owner's single active profile (`displayName`, optional `bio`, optional `handle`); redirects to `/profile` if a profile already exists.                                                                                                                                                                                                                                                                                                                                                                               |
| `/profile`                                    | Owner                             | Main dashboard: latest built artifact in a sandboxed private preview iframe, AI generation prompt/mode/template controls and alternatives, publication review/publish/unpublish, validation/warning consent, moderation status/appeal, publication history and restore, content summary, public handle editing, and links to `/edit`, `/editor`, and `/design` (via the editor).                                                                                                                                                |
| `/edit`                                       | Owner                             | Structured `profile-data-v2` content form: display name, tagline, mood, bio, sections, lists, facts, external links, and avatar upload/remove. Uses optimistic content versioning; a successful save schedules a rebuild of the latest revision.                                                                                                                                                                                                                                                                                |
| `/editor`                                     | Owner                             | Visual document editor: live in-browser compiler/renderer preview, component layout and properties, theme/palette/typography/spacing controls, inline style catalog gallery (not a standalone tab; selecting a card applies it immediately to the draft document), pattern/background controls, AI generation mode picker and template picker, and save/build. “Design code” links to `/design`.                                                                                                                                |
| `/design`                                     | Owner                             | Source/design-code workspace for the latest revision: profile document JSON or ejected code (`Profile.tsx`, `styles.css`), build and private preview, and navigation back to `/editor` or `/profile`.                                                                                                                                                                                                                                                                                                                           |
| `/moderation`                                 | Authenticated; admin-only content | Moderation queue for pending human reviews, review detail, approve/reject decisions with notes, and artifact revocation. The entry is only shown when `/bff/moderation/access` reports `moderator: true`; the API and BFF independently enforce the admin role.                                                                                                                                                                                                                                                                 |
| `/p` (also `/p/{handle}` via static fallback) | Public                            | Public profile route: reads the handle from the pathname (or `?handle=`), fetches anonymous metadata from `/bff/public/profiles/{handle}`, replaces retained aliases with the canonical handle, and embeds the content-origin public artifact in a sandboxed iframe.                                                                                                                                                                                                                                                            |
| `/friends`                                    | Authenticated                     | Trusted social-graph UI: search active profiles by display name or `@username` (published or unpublished pages), see enriched name/handle/avatar rows (display name and `@handle` link to `/p/{handle}`), send/accept/decline/cancel requests, list/remove friends, block/unblock accounts (with inline confirmation for remove/block), and view blocked accounts. Search excludes the caller and inactive accounts and shows relation-aware actions. The blocked-accounts panel does not explain block side effects in the UI. |
| `/posts`                                      | Authenticated                     | Trusted content-service UI: compose a post with optional title, body, `public`/`friends`/`private` audience and up to four image/audio/video attachments uploaded and processed through the bounded media pipeline (progress, remove, alt text and previews); list the owner's posts (including moderation-removed tombstones) with rendered media; edit text/audience/delete with versioned `If-Match`; load more via cursor. Existing attachments are immutable when editing.                                                 |

## Application shell and navigation

`frontend/features/account/AccountShell.tsx` and `useAuth.ts` provide the shared shell and auth guard:

- The top bar contains only the menu button; there are no top-bar links or nav lists.
- The account drawer is opened by the menu button and contains: brand link to `/profile`; profile link with avatar/display name; Friends link; Posts link; Moderation link when applicable; appearance/theme toggle; EN/RO language switcher; Delete account link to `/bff/account/delete?locale=...`; Sign out button.
- The Friends link shows a live count badge when incoming requests are pending; it refreshes on route change and after relationship actions via the shared friends-changed event.
- The drawer closes on route change/backdrop click, supports Escape-to-close with focus return, and locks page scroll while open.
- `useAuth()` calls `/bff/me`; a `401` redirects to `/`, and signed-in pages render only after the session is established.
- A skip-to-content link targets the main content landmark.

## Data and API client

- `frontend/shared/api` wraps shared BFF endpoints and typed DTOs, while each feature's `api.ts` owns its slice calls (`friends`, `posts`, `profile`, `content`, `moderation`, `onboarding`, `public-profile`, `account`). Feature code never talks directly to Profiles, Identity, Social Graph or Content. Posts upload media to `/bff/posts/media`, poll `/bff/posts/media/{id}`, and render normalized variants through the same-origin `/bff/post-media/{mediaId}/{variant}` proxy (the content origin also serves `/post-media/...`). Mutating media requests send CSRF tokens; uploads are bounded by the BFF and Content APIs.
- Mutating requests fetch a CSRF token from `/bff/csrf` and send it in `X-CSRF-TOKEN`; the BFF endpoint filter rejects missing/invalid tokens.
- Content and publication updates send strong numeric `If-Match`/ETag values; `412` maps to a stale-version error in the editor/form.
- Profile preview URLs are short-lived content-origin URLs returned by the BFF; previews are displayed in sandboxed iframes with `allow-scripts allow-popups allow-popups-to-escape-sandbox` and no same-origin permission.
- `/friends` debounces search (300 ms, min 2 chars, stale-response cancellation), posts profile summaries and relationship batches for enrichment/state, and refreshes lists plus the active search after every mutation. Relationship/action errors stay visible in localized banners (403/404/409 map to friendly messages); search has loading/empty/failure states with a Try again action.
- Selecting an editor style applies it immediately; reloading `/editor` recognizes a saved catalog style as selected and reflects the persisted theme. The Docker browser scenario verifies both the saved revision and reload behavior.
- Sign-out builds and submits a real form POST to `/bff/logout` so the browser follows the OIDC end-session redirect chain and clears the Identity session.

## Themes and visual system

- `frontend/app/globals.css` owns light/dark semantic tokens and shared layout classes. See [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) for tokens and component conventions.
- The pre-paint script in `frontend/app/layout.tsx` applies `localStorage["ourspace-theme"]` or the OS preference before hydration to avoid a flash.
- `ThemeProvider` persists the toggle; profile documents keep their own independent theme.
- Responsive layout uses intrinsic grids; dashboard/editor switch to two columns at `960px` and sticky preview behavior is applied in the editor grid.

## Localization

- Supported UI locales: English (`en`, default) and Romanian (`ro`).
- Translations live in `frontend/shared/i18n/index.tsx` (`I18nProvider` / `useTranslation`) and are composed in `frontend/shared/i18n/messages.ts` from each slice's EN/RO `messages.ts` module. Static export renders English first; after hydration the saved locale is restored from `localStorage["locale"]`.
- Selecting a language also writes a non-httpOnly `locale` cookie (`Path=/; SameSite=Lax; Secure`) so server-side flows can read it.
- The BFF `/bff/login` handler reads the `locale` cookie and forwards `ui_locales=ro` to Identity; Identity localizes its account pages from that parameter or `?locale=`. The Delete account BFF redirect forwards `locale`.
- Dates use `dateLocaleMap` (`en-US`, `ro-RO`).
- Provider and generated profile artifacts are not localized by this layer; profile content is user-authored data.

## Accessibility and verification

- Forms use explicit labels; status/error notices use `role="status"`/`role="alert"`; icon-only menu controls have localized `aria-label`/`aria-expanded`/`aria-controls`.
- Global `:focus-visible` outlines and input focus rings are defined in `globals.css`; `prefers-reduced-motion` is respected in shared styles/animations.
- `scripts/test-docker.mjs` runs an Axe WCAG 2 A/AA scan on the editor Styles flow in the real Docker deployment (theme panel active) and checks the account drawer/top-bar structure. Runtime browser tests cover sandboxed links and CSP/iframe isolation. This is representative automated coverage, not a guarantee for arbitrary user-authored profile layouts or every UI state.
- Frontend CI (`quality.yml`) runs `npm run build` in `frontend/`; the runtime quality job runs typecheck, ESLint, Prettier, schema drift, unit/contract/browser tests, and Docker deployment runs the browser scenario.
- Localization, accessibility, and routes are updated together when adding a new page; route changes must also keep the BFF static fallback and Docker test assertions in sync.
