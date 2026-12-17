# Profile style catalog

Status: implemented 2026-12-16. The source of truth is `runtime/document/src/style-catalog.ts`; font stacks and component vocabulary live in `runtime/document/src/catalog.ts`.

## Purpose

The catalog gives creators a broad set of starting points without asking them to write a design brief. Every entry is a typed theme plus a deterministic component recipe, not a prompt-only name. The same definitions feed:

- a Styles tab inside the visual editor with a large live preview of the selected preset rendered from the creator's own content; selecting a catalog card applies that preset immediately to the draft document (then fine-tune in Theme or save/build);
- the searchable/filterable visual-editor catalog and theme-only selector;
- exact no-AI template application;
- freeform document generation (prompt `profile-prompt-v6`);
- guided and ranked generation (`profile-plan-v3` / `profile-ranked-plans-v3`);
- theme-only generation (`profile-theme-v3`).

The prompts are built from the same schema and catalog definitions: component fields, enums, limits, vocabulary descriptions and each preset's complete `StyleComposition` JSON plus default theme are injected at runtime, so newly added components, styles or pattern types reach the model without editing prompt text.

A guided plan can omit `theme`, `layout` and `density` to reproduce the selected preset exactly. Supplying a theme is now an explicit customization rather than a requirement to recreate the preset token by token. Freeform and repair prompts receive the same exact recipes and must stay inside the normal document schema and build policy.

## Catalog overview

### Essentials

- **Minimal**, **Editorial**, **Sidebar**, **Bold**, **Compact** — the original general-purpose starting points, preserved with stable IDs.

### Pattern backgrounds

Backgrounds can be `solid`, `linear`, `radial` or `pattern`. Patterns are pure CSS tiles — a handful of layered gradients, no images, SVGs, data URIs or extra requests — and come in three scales. They are chosen in the editor alongside solid/gradient/glow and applied to the presets below where the era calls for one:

| Pattern     | Look                     | Example preset                        |
| ----------- | ------------------------ | ------------------------------------- |
| `checker`   | Two-tone checkerboard    | MySpace Classic, Scene Queen          |
| `stars`     | Four-point star sparkles | Christmas Classic, New Year Spark     |
| `gingham`   | Woven plaid              | hi5 Sunshine, Cozy Cabin              |
| `grid`      | Fine lines / graph paper | Emo Notebook, Pixel Arcade, Vaporwave |
| `dots`      | Polka dots               | Soft Pastel, Material Cards           |
| `pinstripe` | Thin vertical rules      | Available in the editor               |
| `diagonal`  | Slanted stripes          | Indie Sleaze                          |

### Retro and revival

- **MySpace Classic** (2003–2008) — archived-profile blue, white boxed modules, compact Verdana-first type, square avatar treatment and a pale blue checkerboard page.
- **hi5 Sunshine** (2004–2009) — light panels, warm orange accents and gingham inspired by archived hi5 interfaces, with a readable darkened text/action accent.
- **Scene Queen** (2006–2011) — custom-profile maximalism: black/plum checkerboard, hot pink/cyan, dotted borders and Impact-style display headings.
- **Emo Notebook** (2005–2012) — diary-like graph-paper grid, serif body copy, handwritten display type and dashed rules.
- **Y2K Chrome** (1999–2004) — silvery/lavender grid and geometric type.
- **Pixel Arcade** — fixed-width arcade/terminal typography, phosphor grid, green panels and square panels.
- **Indie Sleaze** (2008–2014) — off-white diagonal-striped texture, condensed display type and a red accent.
- **Vaporwave** (2010s nostalgia) — purple grid atmosphere, cyan and pink details.

These are accessible interpretations of eras and communities, not claims that all users of a platform shared one look or that a preset is a pixel-perfect archive recreation. Animated glitter, cursor trails, autoplay music, marquee text and external background images are deliberately not reproduced.

### Responsive and modern

- **Material Cards** (2014–2018) — mobile-era cards, indigo, chips and lightweight rules.
- **Clean Creator**, **Neo Brutalist**, **Soft Pastel**, **Dark Luxury**, **Cyber Minimal** — current clean, bold, tactile, elegant and retro-tech directions.

### Seasonal and trending

- **Christmas Classic** — cranberry red with gold stars, warm cream text and traditional serif type.
- **Winter Wonderland** — icy blue starry background, snow-white cards and silver-blue detail.
- **Cozy Cabin** — cocoa, cream, terracotta gingham and sturdy serif type.
- **New Year Spark** — midnight navy, gold stars and static confetti-like dots.

The gallery opens on **Trending**, puts seasonal choices first within that view, and also provides **All**, **Essentials**, **Retro**, **Modern** and **Seasonal** filters. Search covers names, IDs, eras, localized descriptions, tags and font names. Seasonal entries are editorial presets inspired by broad trend signals, not officially named trends from a platform or research source.

## Typography

No font files are downloaded and artifact `font-src` remains disabled. IDs map to local stacks with generic fallbacks:

| ID               | Intended use                                    |
| ---------------- | ----------------------------------------------- |
| `system-sans`    | Clean native UI typography                      |
| `humanist-sans`  | Friendly interfaces and Material-inspired cards |
| `geometric-sans` | Y2K, editorial and futuristic headings          |
| `serif-classic`  | Traditional, literary and holiday themes        |
| `serif-modern`   | Elegant portfolios and magazines                |
| `slab`           | Newspapers, cabins and sturdy headings          |
| `mono`           | Technical and terminal themes                   |
| `rounded`        | Soft, friendly and pastel pages                 |
| `handwritten`    | Informal diary/scrapbook headings               |
| `legacy-sans`    | Verdana-first 2000s social-profile typography   |
| `legacy-serif`   | Times-style early personal homepages            |
| `display-impact` | Short scene, indie and neo-brutalist headlines  |
| `pixel-mono`     | Arcade and retro-computing moods                |
| `y2k-script`     | Decorative turn-of-the-millennium headings      |

Archived MySpace and hi5 CSS supports **Verdana-first body text**, with Arial used in some interface/heading contexts. Impact is therefore used for custom scene/display headings, not described as a platform default. Tahoma remains a fallback in the legacy stack rather than being presented as a MySpace/hi5 default. Proprietary fonts are referenced only as locally installed families; no proprietary font files are bundled.

## Component and surface rules

The model receives the exact common component vocabulary:

- `plain` means a flat/transparent component with no box;
- `card` applies the surface color, theme border/radius/shadow and padding;
- `outlined` applies a transparent box with border/radius/padding;
- `accent` applies accent and accent-text colors;
- every component can independently use `start`/`center`/`end` alignment and `narrow`/`normal`/`wide` width.

Divider type and surface are independent axes:

- `line` can be a plain rule or a card/outlined/accent band;
- `dots` can sit on any surface, and accent-surface dots switch to accent-text for visibility;
- `space` provides static vertical breathing room with any surface.

Templates use these combinations deliberately, and tests cover all 12 divider-type/surface pairs. The line renderer now emits its `os-divider-line` modifier so these styles actually apply.

AI template expansion also receives an opaque `{type:"avatar", id:"avatar"}` presence entry when a picture exists. This allows recipes to select square/rounded/circle avatar shapes without sending the asset ID, image or alt text to the model.

## Accessibility and safety

- Every preset is compiled and checked for text/background, text/surface, muted-text/surface and accent-text/accent contrast; shipping a preset with a contrast warning fails the document tests.
- Body text uses readable sizes even where the historical interface used very small type.
- No animation, flashing, autoplay, external images, external font files or third-party embeds are introduced.
- Gradients and decorative color are not the sole text/state cue; the existing semantic headings, lists, visible link hosts and keyboard focus behavior remain unchanged.
- All generated output still passes the strict document schema, content-reference validation, compiler and policy-v2 build.

## Research sources

### Archived interfaces and typography

1. MySpace `master.css` (2007): Verdana/Arial stack, blue module styling, borders and desktop wrapper.  
   https://web.archive.org/web/20070213190847id_/http://x.myspace.com/js/css/master.css
2. Archived MySpace profile markup: blue contact headers, pale-blue detail cells and peach sections.  
   https://web.archive.org/web/20070213190847id_/http://profile.myspace.com/index.cfm?fuseaction=user.viewprofile&friendid=6221
3. Archived customized MySpace profile: evidence for user-defined backgrounds, module styling and scene/custom variants.  
   https://web.archive.org/web/20070213190847id_/http://www.myspace.com/limbeck
4. hi5 CSS (2006 and 2008): Verdana/Arial, light panels, blue/orange accents and the later cleaner treatment.  
   https://web.archive.org/web/20061201123542id_/http://images.hi5.com/styles/style20061107.css  
   https://web.archive.org/web/20081216011802id_/http://static.hi5.com/friend/styles/global_1228959633.css
5. Web Design Museum hi5 captures: collage/photography character in 2006 and cleaner 2008 presentation.  
   https://www.webdesignmuseum.org/gallery/hi5-in-2006  
   https://www.webdesignmuseum.org/gallery/hi5-in-2008
6. Microsoft font documentation for Verdana, Tahoma, Impact and Comic Sans history and intended use.  
   https://learn.microsoft.com/en-us/typography/font-list/verdana  
   https://learn.microsoft.com/en-us/typography/font-list/tahoma  
   https://learn.microsoft.com/en-us/typography/font-list/impact  
   https://learn.microsoft.com/en-us/typography/font-list/comic-sans-ms

### Responsive, Material and current directions

7. Responsive web design history and current small-screen-first guidance.  
   https://alistapart.com/article/responsive-web-design/  
   https://web.dev/articles/responsive-web-design-basics
8. Material 1 guidance for Roboto/Noto, cards and lightweight dividers.  
   https://m1.material.io/style/typography.html  
   https://m1.material.io/components/cards.html  
   https://m1.material.io/components/dividers.html
9. Canva 2026 trend signals: clean editorial, tactile surfaces, scrapbook/collage, retro-tech and bold display type.  
   https://www.canva.com/newsroom/news/design-trends-2026/
10. Adobe 2026 creative trends and prompt-trend analysis: sensory texture, nostalgia, playful maximalism, halftone/grain/glass and warm/cobalt/crimson/cyan palettes.  
    https://blog.adobe.com/en/publish/2025/12/09/four-creative-trends-define-marketing-2026  
    https://blog.adobe.com/en/publish/2026/01/08/halftone-nostalgia-more-2025-top-firefly-prompt-trends
11. Pantone 2026 Cloud Dancer announcement, used only as a broad calm/warm-white seasonal signal.  
    https://www.pantone.com/color-of-the-year/2026

### Accessibility

- WCAG contrast and use of color:  
  https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html  
  https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html
- WCAG target size, moving content and animation from interactions:  
  https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html  
  https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html  
  https://www.w3.org/WAI/WCAG22/Understanding/animation-from-interactions.html
