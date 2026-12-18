# OurSpace visual system

Status: Greenhouse paper, updated 2026-12-17. See [FRONTEND.md](FRONTEND.md) for route behavior, API interactions, localization and build details.

## Direction

OurSpace uses a warm, low-glare palette inspired by paper, sage and cocoa. The product shell should feel calm and editorial; user-created profile pages remain independent and keep the theme chosen in the visual editor. Trusted application UI surrounds the isolated profile artifact rather than injecting controls into generated code.

## Typography

- UI and body: Inter Variable, self-hosted through `@fontsource-variable/inter`.
- Display headings: Lora Variable, self-hosted through `@fontsource-variable/lora`.
- Code, revision source and account IDs: the platform monospace stack (`--font-mono`).
- Auth pages use the same families when available and fall back to system UI/Georgia. Generated profile documents use their own validated theme/catalog fonts.

## Themes and tokens

`frontend/app/globals.css` owns light and dark tokens. The theme follows the operating system by default, with a persisted `ourspace-theme` toggle in the application shell, landing page and public profile header; a pre-paint script in `frontend/app/layout.tsx` applies it before hydration. Identity account pages have a matching system light/dark palette in `AccountPage.cs` and no toggle because their CSP blocks inline scripts.

- Light: warm parchment surfaces, deep green ink, sage accent, cocoa secondary.
- Dark: forest-charcoal surfaces, cream ink, pale sage accent, warm cocoa secondary.
- Core semantic tokens: `--bg`, `--bg-elevated`, `--surface`, `--surface-2`, `--surface-3`, `--border`, `--border-strong`, `--text`, `--text-muted`, `--text-faint`, `--accent`, `--accent-hover`, `--accent-soft`, `--accent-text`, `--secondary`, `--secondary-soft`, `--error-*`, `--warning-*`, `--focus-ring`, `--selection`, `--preview-bg`, `--radius-card`, `--radius-control`, `--radius-pill`, `--shadow-card`, `--shadow-soft`.

Use semantic tokens in new trusted UI. Avoid literal colors except inside the profile-document theme catalog/compiled profile content, where colors are user content.

## Layout and navigation

- **Top bar / drawer only:** the authenticated shell has a single burger button in the top bar; navigation and account controls live in the left slide-out drawer. No top-bar nav/links. The drawer contains brand/profile, Friends (with a compact pending-request count badge when nonzero), Moderation (admin only), Appearance, Language, Delete account and Sign out; it closes on navigation/backdrop/Escape with focus return.
- **Noise budget:** one primary action per area, progressive disclosure for advanced forms (validation/moderation review, restore confirmation, moderation detail), and status/notice text rather than toast spam.
- **Dashboard/editor grids:** width-constrained readable columns; two-column dashboard/editor grids from `960px`, single column below; editor preview stays sticky on wide screens while controls scroll (`os-dashboard-grid`, `os-editor-grid`).
- **Public profile surface:** `/p/{handle}` is a minimal top bar (brand, current profile name/avatar, create-your-own link, theme toggle) around a full-height sandboxed iframe; it does not use the authenticated drawer.
- **Profile styles:** the visual editor's style catalog is inline with live preview (no standalone gallery tab). Selecting a catalog card applies the style to the draft immediately; Save and build persists the resulting document. See [PROFILE_STYLE_CATALOG.md](PROFILE_STYLE_CATALOG.md) for the 23 recipes and typography/accessibility constraints.

## Components

- Primary actions use `accentBtn`; secondary/tertiary actions and destructive confirmations use `ghostBtn` in contained panels (for example unpublish/restore/block confirmations).
- Form controls use `input`/`label` with explicit labels, visible focus rings and shared spacing; error/status banners use `ErrorBanner`/`role="alert"`/`role="status"`.
- Panels use surface, one-pixel border, `--radius-card` and `--shadow-soft`; `/friends` rows use bordered person cards with avatar/initial, display name, `@handle`, and relation-aware compact actions (inline confirmation for remove/block). The people search field is full-width above the relationship grids with debounced loading/empty/error states.
- Editor controls include tabs/panels (Styles, Layout, Theme), component cards, theme swatches/patterns, preview iframe, generation mode picker/template selector and inline idea comparison.
- Drawer profile header shows avatar fallback initial, display name and profile link; public/owner image assets come from `/bff/assets/{id}` and public content origin respectively.
- Shared styles live in `frontend/shared/components/styles.ts`, feature-local `styles.ts`/`formStyles.ts` files and `frontend/app/globals.css`; keep new components semantically consistent rather than adding one-off palettes.

## Responsiveness, accessibility and localization

- Responsive behavior is intrinsic (`auto-fit`/`minmax`) rather than fixed device breakpoints, with the 960px dashboard/editor enhancement above.
- Use semantic headings, lists, labels, `aria-current="page"` on active navigation, accessible names for icon-only buttons, focus-visible outlines and `prefers-reduced-motion` handling. The skip-to-content link is first in the shell.
- Automated coverage includes the Docker editor Styles flow Axe scan (WCAG 2 A/AA tags) and runtime browser link/CSP isolation tests; this is representative, not exhaustive for user-generated profile layouts.
- All trusted UI strings should go through `frontend/shared/i18n` (composed from per-slice `messages.ts` modules) for EN/RO where the screen is localized; identity forms carry their own EN/RO translations. Locale persistence/forwarding is described in [FRONTEND.md](FRONTEND.md).
