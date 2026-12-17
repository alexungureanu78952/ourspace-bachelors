# Profile document, component catalog and policy v2

Status: approved specification, 2026-11-22. Decisions were approved by the user on 2026-11-22. Phase 1 is implemented (runtime core, eject, content storage and form, document revisions, v2 build snapshots, live browser preview and the visual editor). Phase 2 document-target generation, schema-derived prompts and the semantic rubric are implemented; the full document-target real-provider benchmark is recorded in [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md). Phase 3 external links and Phase 4 profile pictures are implemented (2026-11-23); image moderation remains required before public hosting. Implementation follows the phases in section 11. Each phase records its evidence and updates this document.

Related: [runtime-v1 contract](RUNTIME_V1_CONTRACT.md), ADR-007 (capability evolution), ADR-013 to ADR-015, [social platform architecture](SOCIAL_PLATFORM_ARCHITECTURE.md).

## 1. Decisions this specification implements

| #   | Decision (user-approved 2026-11-22)                                                                                                                                                                                 |
| --- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| D1  | A typed **profile document** (components + theme, JSON) is the primary authoring format. Both the visual editor and AI generation produce it. Hand-written code stays available as a one-way "eject".               |
| D2  | MVP components: the text and layout group, plus external links and a profile picture. An image gallery is a later extension if time allows.                                                                         |
| D3  | Policy v2 adds `linear-gradient`, `radial-gradient`, `minmax()` and the exact pseudo-classes `:hover`, `:focus`, `:focus-visible`. `@media` is deferred until measurements show intrinsic layouts are insufficient. |
| D4  | Social components (top friends, recent posts, guestbook) get reserved placements now. The trusted application fills them once the social services exist.                                                            |

## 2. Goals and non-goals

Goals:

- Non-technical creators build a profile visually, with no code.
- AI output becomes small, schema-constrained JSON. This should be more reliable than free-form JSX, and the result stays editable in the visual editor.
- Personal content and layout stay separate. The AI only ever sees the layout (ADR-015 data minimization).
- The security boundary is unchanged: every profile, however authored, passes the versioned validator and the trusted renderer before an artifact exists.

Non-goals for this specification: arbitrary HTML or JavaScript, third-party embeds (music players, video, social widgets), animations and transitions, custom font files, `@media`, and content moderation.

## 3. Architecture

```
            ┌─────────────────────────┐   ┌───────────────────────────┐
            │ Visual editor (browser) │   │ AI generation (generator) │
            └────────────┬────────────┘   └─────────────┬─────────────┘
                         │      profile document (JSON)   │
                         └───────────────┬───────────────┘
                                         ▼
  profile content (data v2)     Profiles: immutable revision (authoring = document)
  edited in a form, never       ─────────────────────────────────────────────────
  sent to the AI                build worker: document validation → compiler → tree + CSS
             │                         → tree/CSS validation (policy v2) → trusted renderer → artifact
             └──────────────────────────────────▲  (data snapshot bound at build time)
```

- **Content and layout are separate records.** Profile content (section 4) holds everything personal: name, bio, lists, facts, links, avatar. It is edited in a form, stored on the profile, and bound at build time. The document (section 5) holds only structure and style, and refers to content by stable ID.
- **The compiler produces the validated tree directly.** It turns a document into a profile-tree-v2 plus a stylesheet. It is pure and deterministic: no Node built-ins, no I/O, the same output for the same input. Document revisions therefore skip the JSX parser. The compiler output still goes through `validateTree`, `validateCss` and the trusted renderer, so a compiler bug cannot bypass policy.
- **The compiler also prints code.** For eject, the same compiler prints the tree as constrained JSX source (profile-source-v2, section 7). Eject creates a new `code` revision whose parent is the document revision. Code revisions cannot be converted back into documents.
- **Where it runs.** The build worker is authoritative. Because the compiler is pure, the editor can also run it in the browser for an instant, non-authoritative preview (phase 1b). Artifacts and publication always come from the worker.
- **New module.** The document schema, validator and compiler live in runtime/document. It may import contracts only; the worker, the frontend and the benchmark depend on it. The ESLint import boundaries are extended accordingly.

## 4. Profile content (profile-data-v2)

The content is personal and public once published. It is never sent to the AI provider. Every collection item has a stable ID matching `^[a-z0-9-]{1,40}$`, unique within its collection. Text is plain text, always rendered as text by React.

| Field         | Type and limits                                                | Notes                                                                                                                                             |
| ------------- | -------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- |
| `displayName` | 1–200 characters                                               | Unchanged from v1                                                                                                                                 |
| `tagline`     | 0–120 characters                                               | New: a short line under the name                                                                                                                  |
| `mood`        | 0–80 characters                                                | New: status line ("Mood: …")                                                                                                                      |
| `bio`         | 0–2000 characters                                              | Unchanged semantics; limit aligned with the UI                                                                                                    |
| `sections[]`  | ≤ 20 × {`id`, `heading` 1–120, `body` 0–4000}                  | Unchanged shape                                                                                                                                   |
| `lists[]`     | ≤ 10 × {`id`, `title` 1–80, `items[]` ≤ 30 × 1–200 characters} | New: interests, favorite music/films/books                                                                                                        |
| `facts[]`     | ≤ 5 × {`id`, `items[]` ≤ 20 × {`label` 1–60, `value` 1–200}}   | New: a short label/value list such as location or languages. A legacy `title` may remain in stored JSON but is ignored and not edited or rendered |
| `links[]`     | ≤ 20 × {`id`, `label` 1–80, `url`}                             | New: see section 8.1 for URL rules                                                                                                                |
| `avatar`      | optional {`assetId`, `alt` 1–200}                              | New: see section 8.2. Alt text is required                                                                                                        |

Storage: the content lives as a validated JSON document on the profile in Profiles, with limits mirrored in .NET, as `SourceBundle` does today. It is written through `PUT /api/v1/profiles/{id}/content` with an If-Match version. Builds snapshot it as today, and the runtime revalidates it as profile-data-v2. Legacy v1 data (name, bio, sections) maps losslessly to v2.

## 5. Profile document (profile-document-v1)

```jsonc
{
  "schemaVersion": "profile-document-v1",
  "theme": {
    /* section 6 */
  },
  "layout": {
    "kind": "single" | "two-column" | "sidebar-left" | "sidebar-right",
    "regions": { "main": [/* components */], "aside": [/* components, sidebar/two-column only */] },
    "socialSlots": [{ "slot": "top-friends" | "recent-posts" | "guestbook", "placement": "before" | "after" | "aside" }]
  }
}
```

- At most 40 components in total. Component IDs match `^[a-z0-9-]{1,40}$` and are unique within the document; the compiler derives class names from them.
- `header`, `about`, `sections` and `facts` occur at most once. They describe a single part of the page; repeating a section, list or divider component is the way to add more structure.
- Every component may carry `style`: `surface` (`plain` | `card` | `outlined` | `accent`), `align` (`start` | `center` | `end`) and `width` (`narrow` | `normal` | `wide`). Unknown fields are rejected, never ignored. `align` is logical: `start` and `end` follow the text direction, so right-to-left pages mirror without extra rules.
- Free text inside the document is limited to short decorative labels: `heading` up to 80 characters, wherever a component allows one. Personal content belongs in profile content. This keeps the document safe to send to the AI and states the rule explicitly.
- Content references (`contentId`) must resolve at build time. A dangling reference is a document diagnostic with a JSON-pointer path, not a crash. An unused content item is simply not shown.

### 5.1 Component catalog

| Type       | Fields                                                                                         | Binds                                    | Renders as                                                              |
| ---------- | ---------------------------------------------------------------------------------------------- | ---------------------------------------- | ----------------------------------------------------------------------- |
| `header`   | `showTagline`, `showMood` (bool); `avatar`: `none` \| `circle` \| `rounded` \| `square`        | displayName, tagline, mood, avatar       | `header` with h1, optional p elements and the avatar beside the text    |
| `about`    | `heading?`                                                                                     | bio                                      | `section` with optional h2 and p                                        |
| `section`  | `contentId`; `variant`: `plain` \| `quote` \| `highlight`                                      | one `sections[]` item                    | `section` with h2 and p; the quote variant uses a `blockquote`-styled p |
| `sections` | `variant` (as above); `columns`: `1` \| `auto`                                                 | all `sections[]` not placed individually | repeated `section` elements                                             |
| `list`     | `contentId`; `presentation`: `bullets` \| `numbered` \| `chips`                                | one `lists[]` item                       | `section` with h2 and `ul`/`ol`                                         |
| `facts`    | `contentId`; `presentation`: `rows` \| `grid`                                                  | one `facts[]` item                       | `section` with label/value pairs; `div` grid with `strong` labels       |
| `links`    | `heading?`; `presentation`: `buttons` \| `list`                                                | `links[]`                                | `nav` region with safe anchors (section 8.1)                            |
| `divider`  | `divider`: `line` \| `space` \| `dots` (renamed from `style` to avoid the common style object) | none                                     | `hr` or a spacer                                                        |

Header composition keeps the avatar inside the text flow. The avatar is a flex sibling of an `.os-header-text` wrapper holding the name, tagline and mood; that wrapper is capped at 38rem and tagged `dir="auto"` so a name in another script sets its own direction. `align: start` places the avatar at the inline start, `center` centers the pair, and `end` mirrors the pair to the inline end. The avatar is 84px, so long names wrap inside the text column instead of pushing or overlapping the picture.

Social slots (D4) are **outside** the sandboxed artifact. Per SOCIAL_PLATFORM_ARCHITECTURE.md, private or viewer-dependent data must never be baked into a public artifact, and generated profile code receives no social credentials. `socialSlots` therefore records only where the trusted application places its own components relative to the iframe: before it, after it, or in an aside column next to it. Until the social services exist, the application ignores slots, and the editor shows them as "coming soon". In-frame slots would need a validated host protocol and a separate ADR.

## 6. Theme

Every value is an enumeration or a bounded number, so the GUI can offer controls and the AI cannot produce out-of-policy CSS.

| Group        | Fields                                                                                                                                                                                                                                        |
| ------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `palette`    | `background`, `surface`, `text`, `mutedText`, `accent`, `accentText`, `border`. Each is `#rrggbb`                                                                                                                                             |
| `background` | `{kind: "solid"}` (uses palette.background), `{kind: "linear", angle: 0–359, stops}`, `{kind: "radial", stops}` (`stops` holds 2–4 × {`color` `#rrggbb`, `at` 0–100}) or `{kind: "pattern", pattern, ink, scale}` (CSS-only tiles; see below) |
| `typography` | `headingFont`, `bodyFont` from the font list below; `scale`: `compact` \| `normal` \| `large`; `headingWeight`: 400 \| 600 \| 700 \| 800; `headingCase`: `normal` \| `uppercase`; `letterSpacing`: `tight` \| `normal` \| `wide`              |
| `shape`      | `radius`: 0 \| 4 \| 8 \| 12 \| 16 \| 24; `borderWidth`: 0 \| 1 \| 2 \| 4; `borderStyle`: `solid` \| `dashed` \| `dotted` \| `double`                                                                                                          |
| `spacing`    | `compact` \| `normal` \| `relaxed`                                                                                                                                                                                                            |
| `shadow`     | `none` \| `soft` \| `strong`                                                                                                                                                                                                                  |
| `hover`      | `none` \| `lift` \| `accent`. Decorative only: hover changes shadow, border or background, never visibility or content                                                                                                                        |

Pattern backgrounds: `pattern` is one of `checker`, `stars`, `pinstripe`, `grid`, `dots`, `gingham`, `diagonal`; `ink` is `#rrggbb`; `scale` is `small` | `medium` | `large`. The compiler expands each to a few layered `linear-gradient`/`radial-gradient` tiles with fixed pixel sizes and the palette background as the final layer. No image, data URI, SVG or extra request is involved, so artifacts stay deterministic and lightweight. Contrast checks compare text against `palette.background`.

Fonts: there are no font files (font-src stays `'none'`), so each font ID maps to a stack of widely installed fonts with a generic fallback: `system-sans`, `humanist-sans`, `geometric-sans`, `serif-classic`, `serif-modern`, `slab`, `mono`, `rounded`, `handwritten`, `legacy-sans`, `legacy-serif`, `display-impact`, `pixel-mono`, `y2k-script`. The exact stacks are part of the compiler version. See [the style catalog](PROFILE_STYLE_CATALOG.md) for era guidance.

Contrast: the document validator computes WCAG 2.2 contrast ratios for text/background, text/surface, mutedText/surface and accentText/accent. For gradients, it checks text against every stop. A ratio below 4.5:1 is a `warning` diagnostic. Warnings never block a build. The editor shows them next to the affected color control, and AI repairs receive them as feedback once. Whether low contrast should block publication is open decision O3.

## 7. Compiler rules (document → tree + CSS)

- **Determinism.** Output depends only on the document and the compiler version (`profile-compiler-v1`). Content is bound later by the renderer, so changing content never recompiles a layout. Artifact metadata records document schema, compiler and policy versions.
- **Class names.** Generated classes are `os-<type>` for the component type and `os-c-<id>` per component, plus theme classes on `main`. There are no inline styles.
- **Layout.** All layouts are intrinsic and responsive without `@media` (D3):
  - single column: `max-width` + auto margins;
  - two-column and sidebar: `display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr))`, plus `minmax()` column ratios for sidebars, so narrow screens collapse to one column;
  - chips and fact grids: `flex-wrap` or auto-fit grids;
  - headings: `clamp()` for fluid size;
  - long words: `overflow-wrap: anywhere`.
- **Hover and focus.** `hover: lift | accent` emits `:hover` and `:focus-visible` rules on cards and links. Focus styles are always emitted for links, whatever the theme, so keyboard focus stays visible (accessibility).
- **Semantics.** Exactly one `h1` (the header, or a visually plain fallback if no header component exists), section headings as `h2`, lists as real lists, and links in a labelled `nav`. Component order is document order, which is also reading order.
- **Budgets.** A document that would compile beyond the policy limits (500 nodes, 100 CSS rules) is rejected by the document validator with a size diagnostic. The compiler never emits output it knows the validator will reject.
- **Eject.** The printer renders the same tree as profile-source-v2 JSX (binding components below) and the same CSS. A round-trip test proves that `parse(print(tree))` equals `tree` for every catalog component.

### 7.1 Tree v2 and source v2 bindings

Tree v1 nodes (`element`, `text`, `data`, `sections`) remain. Tree v2 adds content-binding nodes, rendered only by the trusted renderer:

| Tree node                             | Source v2 JSX (string-literal props only)   | Renders                                   |
| ------------------------------------- | ------------------------------------------- | ----------------------------------------- |
| `data` with field `tagline` or `mood` | `{data.tagline}`, `{data.mood}`             | text                                      |
| `sections`                            | `<Sections />`                              | every section not placed individually     |
| `section` with `ref`                  | `<Section id="about-me" />`                 | one section (h2 + p)                      |
| `list` with `ref` and `presentation`  | `<List id="music" presentation="chips" />`  | h2 + ul/ol                                |
| `facts` with `ref` and `presentation` | `<Facts id="basics" presentation="grid" />` | label/value pairs                         |
| `links` with `presentation`           | `<Links presentation="buttons" />`          | safe anchors (section 8.1)                |
| `avatar` with `shape`                 | `<Avatar shape="circle" />`                 | img from the content origin (section 8.2) |

The binding components are a closed, versioned set; they are not user-defined components. Code-mode authors keep the v1 rule that hrefs and image sources can never be written literally. URLs reach the page only through validated content, so a layout cannot hide a link destination or load a foreign image.

## 8. New capabilities

Each item follows the ADR-007 change process: a user need, a security evaluation, hostile fixtures, an ADR, and enablement only after its checks pass.

### 8.1 External links

- **URL rules** (validated in Profiles and again in the runtime):
  - `https:` only, at most 2048 characters;
  - no credentials, no IP-literal hosts, no `localhost`/`.local`, and the host must contain a dot;
  - normalized with WHATWG URL parsing, and the normalized form is stored.
- **Rendering.** The trusted renderer emits `<a href rel="noopener noreferrer nofollow ugc" target="_blank" referrerpolicy="no-referrer">`. The visible text is the label followed by the destination host, e.g. "My blog (example.com)", with internationalized hosts shown in punycode. This prevents a label from disguising where a link goes.
- **Artifact policy (artifact v2).** The CSP sandbox gains `allow-popups allow-popups-to-escape-sandbox`, so links open in a new tab without inheriting the sandbox. `allow-top-navigation` and `allow-same-origin` stay excluded: a profile can never navigate the application frame, and its document keeps an opaque origin. The preview iframe's `sandbox` attribute is extended the same way.
- **Tests.** Hostile fixtures cover `javascript:`, `data:`, `http:`, mixed-case schemes, whitespace and control characters, credentials, IP literals, homograph hosts (punycode display), and attempts to put `href` in code-mode JSX.

### 8.2 Profile picture

- **Upload.** Upload goes through the BFF to Profiles: `POST /api/v1/profiles/{id}/assets/avatar`. It accepts JPEG, PNG or WebP up to 5 MB, detected from the file's bytes, not its extension or MIME type.
- **Processing.** Images are decoded and re-encoded server-side, which strips all metadata, including EXIF GPS location. The result is a square WebP at most 512×512. Processing runs with size, pixel-count and time limits, as a job in the build worker or an equivalent bounded worker, never in the API process. The image library is open decision O1.
- **Storage.** Stored assets are immutable: a random 128-bit asset ID, the bytes, a SHA-256 digest, the owner and the profile.
- **Serving.** Assets are served from the content origin at `/assets/{assetId}` with `Content-Type: image/webp`, `nosniff`, `Cross-Origin-Resource-Policy: cross-origin` and long-lived immutable caching. The sandboxed artifact has an opaque origin, so `same-site` would block its own avatar. Artifact v2 CSP changes `img-src 'none'` to the exact content origin.
- **Privacy.** An asset ID is a capability: anyone holding it can fetch the image. This matches its eventual public use. Before publication exists, avatars are reachable only by whoever knows the ID. Deleting an avatar removes the asset, and later builds stop referencing it.
- **Out of scope.** Moderation of uploaded images is not part of this specification and must be addressed before public hosting.

### 8.3 Policy v2 (profile-policy-v2)

| Change           | Rule                                                                                                                                                                                                                                                                                                                                    |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Functions        | Add `linear-gradient`, `radial-gradient` and `minmax`. Gradient arguments may contain only colors (hex, rgb/rgba/hsl/hsla), angles, `to <side>`, percentages and lengths. No nested `url()` or `var()`; the existing word checks stay                                                                                                   |
| Pseudo-classes   | Allow exactly `:hover`, `:focus` and `:focus-visible`, at most once per compound selector and only at its end. Rejected: pseudo-elements (`::before`/`::after`, which would let CSS inject text through `content`), `:visited` (history sniffing), functional pseudo-classes (`:not()`, `:has()`, `:is()`) and every other pseudo-class |
| Selector parsing | Replace the character whitelist with a real selector parser (`postcss-selector-parser`, pinned), allowing type, class, ID, the descendant and `~`/`+` combinators, commas, and the pseudo-classes above. `>`, `<`, `*`, attribute selectors and escapes stay rejected                                                                   |
| Properties       | Add `text-transform`, `list-style-type`, `overflow`, `overflow-wrap`, `aspect-ratio`, `object-fit` and `grid-column`. The compiler needs each one; together they add no new loading or scripting capability                                                                                                                             |
| Unchanged        | No at-rules (no `@media`, `@import`, `@font-face`, `@keyframes`), no `url()`, no custom properties, no `!important`, no transitions or animations. All existing limits remain                                                                                                                                                           |

Policy v1 remains accepted for existing revisions and artifacts. New revisions use v2. The prompt is regenerated from the v2 policy automatically.

## 9. AI generation with documents

- **Target.** The generator targets the document by default (prompt `profile-prompt-v6`). Its structured-output JSON schema is generated from the same Zod definitions as the document validator, so the model's output format cannot drift from what is accepted.
- **What the model sees.** The system prompt is generated from those same definitions rather than copied: component types and fields come from `componentSchema`, layout and theme fields/enums/ranges come from the document schemas, limits and contrast thresholds come from the shared constants, and component/theme vocabulary names and meanings come from `runtime/document/src/catalog.ts`. Every exact recipe in the [profile style catalog](PROFILE_STYLE_CATALOG.md) is included as its complete `StyleComposition` JSON and default theme, with the recipe field mapping derived from `COMPOSITION_GUIDE`, so presets such as MySpace Classic, Christmas Classic or Scene Queen can be reproduced accurately without a style hardcoded into the prompt. No CSS rules are needed: the schema constrains the output. The user message carries only the creator's description, plus the current document when the creator starts from it. Documents hold no personal content (section 5), so the provider never sees personal data unless the creator types it into the description. Avatar presence is an opaque boolean catalog entry; image metadata is never included.
- **Guided presets.** Plan and ranked prompts use `profile-plan-v3` and `profile-ranked-plans-v3`. They receive the schema-derived component types, style vocabulary guides and full style catalog, including exact recipes and patterns. Omitting theme/layout/density reuses the selected preset exactly; a complete theme is optional for deliberate customization. Theme-only mode (`profile-theme-v3`) receives the chosen recipe, its field meanings, the vocabulary guides and starting preset.
- **Repairs.** Repairs use `profile-repair-v3` and receive document-validator diagnostics with JSON-pointer paths and contrast warnings. Schema-constrained output should make most repairs unnecessary; the benchmark measures this.
- **Evaluation.** `npm run benchmark -- --yes --target both [--semantic]` runs the production prompt, provider adapter, sandboxed validator and bounded repair loop on the fixed scenarios. It records first-try validity, success rate, calls, tokens and latency per target/scenario; `--semantic` adds a separate strict-JSON rubric call (`profile-semantic-rubric-v1`) scoring styleAccuracy, layoutFit, readability and briefAdherence (1–5) with notes and token usage.
- **Code target.** Code-target generation (current behavior) stays available behind `GENERATION_TARGET=code`, as an experiment and for comparison. The benchmark runs both targets on the same scenarios and records the target with each result. This is the planned evaluation for the thesis chapter.

## 10. Versions and compatibility

| Contract | New identifier        | Compatibility                                                                                                                                                      |
| -------- | --------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Content  | `profile-data-v2`     | v1 data maps losslessly; builds snapshot v2                                                                                                                        |
| Document | `profile-document-v1` | New                                                                                                                                                                |
| Compiler | `profile-compiler-v1` | Recorded in artifact metadata; a compiler change creates new artifacts and never rewrites old ones                                                                 |
| Source   | `profile-source-v2`   | Adds `authoring: document \| code`. Document bundles carry `profile.json`; code bundles add the binding components. v1 bundles stay valid                          |
| Tree     | `profile-tree-v2`     | Adds the binding nodes from section 7.1                                                                                                                            |
| Policy   | `profile-policy-v2`   | Section 8.3; v1 still accepted for existing revisions                                                                                                              |
| Runtime  | `profile-runtime-v2`  | Renders tree v2; the v1 runtime stays available for v1 artifacts                                                                                                   |
| Artifact | `profile-artifact-v2` | CSP: `img-src` content origin, sandbox popups (section 8)                                                                                                          |
| Prompt   | `profile-prompt-v6`   | Document target with schema-derived component/theme guidance, mood mapping guidance and exact style recipes; v5/v4/v3/v2 remain historical, v2 for the code target |

Versions are explicit and never default to "latest" (RUNTIME_V1_CONTRACT.md). Unknown versions fail with diagnostics.

## 11. Implementation phases and acceptance criteria

1. **Phase 1: content, document and editor for the text and layout group.**
   - Build: data v2 (without links and avatar), document v1, compiler, policy v2 (functions, pseudo-classes, properties), tree/runtime/artifact v2 for content bindings, document revisions and builds, the content form, and the visual editor (palette, regions, reordering via buttons as well as drag, properties panel, theme panel, contrast warnings).
   - Accept when:
     - every catalog component compiles, validates, renders and passes the accessibility scan;
     - compiler determinism and eject round-trip tests pass;
     - the hostile policy-v2 fixtures are rejected;
     - v1 artifacts still serve unchanged;
     - an editor session produces a valid preview with no code.
   - **1b:** live in-browser preview with the pure compiler.
   - **Implemented 2026-11-22 (runtime core):** `runtime/document` now holds the document schema, validator, contrast warnings and deterministic compiler. Contracts gain `profile-data-v2`, `profile-source-v2`, `profile-tree-v2`, `profile-runtime-v2`, `profile-artifact-v2`, policy v2 and their JSON schemas. The renderer binds section/list/facts nodes, and `assembleDocumentArtifact` validates and compiles a `profile.json` bundle. Evidence: `runtime/document/test/document.test.ts` covers every catalog component, determinism, the fallback h1, dangling references, size limits, contrast warnings, all fonts/layouts, hostile and allowed policy-v2 fixtures, legacy data upgrade, the eject round trip, code and document artifact v2, and unchanged v1 artifacts. `runtime/authoring/src/jsx.ts` parses source v2 binding components, and the build worker selects the v1 or v2 runtime descriptor per claimed source. Profiles now stores `profile-data-v2` (`GET`/`PUT /api/v1/profiles/{id}/content`, If-Match version) and the edit page is the content form; the BFF relays both routes. Revisions accept profile-source-v2 document and ejected code bundles, builds snapshot v2 content, the worker selects the v2 runtime, and Profiles verifies profile-artifact-v2 metadata. Evidence: `DocumentRevisionApiTests` covers a document revision, its v2 build snapshot and an ejected code revision. The visual editor (`/editor`) adds the live browser preview via the pure compiler, palette and theme panels, both regions, reordering by drag and buttons, per-component properties and contrast warnings. Automated browser/accessibility coverage for the editor Styles flow, pattern build and account drawer is now part of scripts/test-docker.mjs.
2. **Phase 2: AI targets documents.** Build the document generator, prompt v3 (subsequently evolved to v6 with schema-derived prompts/style catalog) and the benchmark target comparison. Accept when: scripted-provider tests cover generate and repair, and a benchmark run on a real provider records both targets.
   - **Implemented 2026-11-22:** `GENERATION_TARGET` defaults to document. Prompt v3 carries the component/theme catalog and a content-id catalog (identifiers and types only), and its output schema is derived from `documentSchema`. The generator validates shape, semantics and references before reporting a candidate, which Profiles turns into a profile-source-v2 revision. Repairs receive the previous document and build findings. The benchmark supports `--target document|code|both`. Evidence: scripted tests for a valid document, a dangling reference and an invalid shape; a PostgreSQL test for the content catalog, a v2 build snapshot and the document repair. The real-provider document-target benchmark and semantic rubric are recorded in [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md).
3. **Phase 3: external links** (section 8.1) together with focus styles. Accept when: the URL and rendering fixtures pass, links open in a new tab from the sandboxed preview, and the application frame cannot be navigated.
   - **Implemented 2026-11-23:** `profile-data-v2.links`, the `links` document component, the trusted anchor/focus renderer, shared URL policy in contracts and Profiles, the content form and visual editor controls, and the artifact-v2 sandbox popup permission are in place. Evidence: runtime link policy fixtures include `javascript:`, `data:`, `http:`, mixed-case schemes, credentials, IP literals, `localhost`, `.local`, whitespace and IDN punycode rendering; code-mode `href` remains rejected. Browser popup behavior is covered end-to-end by the document-link browser test (popup opens with no referrer under the artifact CSP and iframe sandbox).
4. **Phase 4: profile picture** (section 8.2). Accept when: metadata stripping is verified on files with GPS EXIF, oversized and malformed uploads are rejected within limits, and the asset is served only from the content origin under the updated CSP.
   - **Implemented 2026-11-23:** upload jobs, the separate `assets` worker with sharp, immutable WebP assets, content-origin `/assets/{id}` serving, avatar bindings in the compiler/renderer, content and editor controls, and artifact-v2 `img-src` restriction are in place. Evidence: worker tests cover a JPEG with EXIF becoming a 512x512 metadata-free WebP, malformed and oversized inputs, and runtime tests assert the absolute asset URL and CSP. A page with an avatar always requires a human moderator to review the image after AI text moderation. A background collector removes unreferenced assets after the configured retention.
5. **Later, optional:** image gallery (reusing section 8.2 assets), `@media` if the benchmark or user testing shows intrinsic layouts are insufficient, and social slots once the social services exist.

ADR updates: a new ADR-016 records D1–D4 and this architecture. ADR-007 entries record each capability as it is enabled (policy v2, links, images). RUNTIME_V1_CONTRACT.md gets a v2 companion. SOCIAL_PLATFORM_ARCHITECTURE.md references the slot rule in section 5.1.

## 12. Open decisions

| #   | Question                                                                           | Recommendation                                                                                                                                            |
| --- | ---------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| O1  | Image library for re-encoding avatars                                              | Resolved 2026-11-23: `sharp` (Apache-2.0, libvips) in the separate `assets` Node worker.                                                                  |
| O2  | Is a "leaving OurSpace" confirmation needed for links, on top of the visible host? | Resolved for MVP: visible destination host + `target="_blank"` + `rel="noopener noreferrer nofollow ugc"`; no interstitial. Revisit before public hosting |
| O3  | Should low contrast block publication or only warn?                                | Resolved: warn only; publication requires explicit warning acknowledgement, not a block (contrast warnings never block builds)                            |
| O4  | Live preview in the browser (phase 1b) or build-pipeline preview only?             | Resolved: live browser preview (phase 1b) is implemented in `/editor` with the pure compiler; persisted builds/previews remain the server source of truth |
