# OurSpace visual system

Status: Greenhouse paper, 2026-11-24.

## Direction

OurSpace uses a warm, low-glare palette inspired by paper, sage and cocoa. The product shell should feel calm and editorial; user-created profile pages remain independent and keep the theme chosen in the visual editor.

## Typography

- UI and body: Inter Variable, self-hosted through `@fontsource-variable/inter`.
- Display headings: Lora Variable, self-hosted through `@fontsource-variable/lora`.
- Code and revision source: the platform monospace stack.
- Auth pages use the same families when available and fall back to the system UI and Georgia.

## Themes

`frontend/app/globals.css` owns the light and dark tokens. The theme follows the operating system by default, with a persisted toggle in the application shell, landing page and public profile header.

- Light: warm parchment surfaces, deep green ink, sage accent, cocoa secondary.
- Dark: forest-charcoal surfaces, cream ink, pale sage accent, warm cocoa secondary.
- The pre-paint script in `frontend/app/layout.tsx` applies the saved or system theme before React hydrates.
- Identity account pages have a matching system light/dark palette in `AccountPage.cs`; they do not have a toggle because their CSP blocks inline scripts.

## Tokens

Core tokens include `--bg`, `--surface`, `--surface-2`, `--border`, `--text`, `--text-muted`, `--accent`, `--accent-soft`, `--accent-text`, `--secondary`, `--error-*`, `--warning-*`, `--radius-card`, `--radius-control`, `--shadow-card` and `--shadow-soft`.

Use semantic tokens in new UI. Avoid literal colors except inside the profile-document theme catalog, where colors are user content.

## Components

- Primary actions use `accentBtn`; secondary actions use `ghostBtn`.
- Form controls use `input`/`label` and the shared focus ring.
- Panels use a surface, one-pixel border, `--radius-card`, and `--shadow-soft`.
- The layout is intentionally airy: two-column dashboard/editor grids at 960px, one column below.
- The design respects `prefers-reduced-motion`.
