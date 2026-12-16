/** The closed component catalog and theme vocabulary of profile-document-v1. */

export const FONT_STACKS = Object.freeze({
  'system-sans':
    'system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif',
  'humanist-sans': '"Segoe UI", "Trebuchet MS", Verdana, Tahoma, sans-serif',
  'geometric-sans': '"Century Gothic", "Avenir Next", Futura, "Trebuchet MS", sans-serif',
  'serif-classic': 'Georgia, "Times New Roman", Times, serif',
  'serif-modern': '"Iowan Old Style", "Palatino Linotype", Palatino, "Book Antiqua", serif',
  slab: 'Rockwell, "Roboto Slab", "Courier New", serif',
  mono: '"Cascadia Mono", Consolas, "Liberation Mono", Menlo, monospace',
  rounded: '"Varela Round", Nunito, "Segoe UI", system-ui, sans-serif',
  handwritten: '"Segoe Print", "Bradley Hand", "Comic Sans MS", cursive',
  'legacy-sans': 'Verdana, Tahoma, Arial, "Helvetica Neue", sans-serif',
  'legacy-serif': '"Times New Roman", Times, Georgia, serif',
  'display-impact': 'Impact, Haettenschweiler, "Arial Narrow Bold", "Arial Narrow", sans-serif',
  'pixel-mono': '"Lucida Console", Monaco, "Courier New", monospace',
  'y2k-script': '"Brush Script MT", "Segoe Script", "Bradley Hand", cursive',
} as const);
export type FontId = keyof typeof FONT_STACKS;

export const FONT_IDS = Object.keys(FONT_STACKS) as FontId[];

/** Human-facing names and prompt guidance; every stack still works without downloading font files. */
export const FONT_CATALOG: Readonly<Record<FontId, { name: string; description: string }>> =
  Object.freeze({
    'system-sans': {
      name: 'System Sans',
      description: 'Crisp native UI lettering for clean, current profiles.',
    },
    'humanist-sans': {
      name: 'Humanist Sans',
      description: 'Friendly Segoe UI/Trebuchet-style lettering for approachable pages.',
    },
    'geometric-sans': {
      name: 'Geometric Sans',
      description: 'Century Gothic/Futura-style geometry for Y2K and modern editorial looks.',
    },
    'serif-classic': {
      name: 'Classic Serif',
      description: 'Georgia/Times-style letterforms for traditional, literary and holiday themes.',
    },
    'serif-modern': {
      name: 'Modern Serif',
      description: 'Palatino-style elegance for premium portfolios and magazines.',
    },
    slab: {
      name: 'Slab Serif',
      description: 'Rockwell-style sturdy headings for newspapers, cabins and bold statements.',
    },
    mono: {
      name: 'Modern Mono',
      description: 'Cascadia/Consolas-style monospace for technical and terminal themes.',
    },
    rounded: {
      name: 'Rounded Sans',
      description: 'Soft rounded lettering for friendly pastel and compact layouts.',
    },
    handwritten: {
      name: 'Handwritten',
      description:
        'Casual handwriting for diary and emo-inspired headings; use sparingly for body text.',
    },
    'legacy-sans': {
      name: 'Legacy Sans · Verdana/Tahoma',
      description:
        'Compact screen fonts associated with 2000s social profiles and early web interfaces.',
    },
    'legacy-serif': {
      name: 'Legacy Serif · Times',
      description: 'Early-web Times-style text for personal homepages and nostalgic documents.',
    },
    'display-impact': {
      name: 'Display Impact',
      description:
        'Heavy condensed headlines for scene, indie-sleaze and neo-brutalist compositions.',
    },
    'pixel-mono': {
      name: 'Pixel Mono',
      description:
        'Lucida Console/Courier-style fixed-width type for arcade and retro-computing moods.',
    },
    'y2k-script': {
      name: 'Y2K Script',
      description:
        'Playful script for turn-of-the-millennium decorative headings, not long body copy.',
    },
  });

export const LAYOUT_KINDS = ['single', 'two-column', 'sidebar-left', 'sidebar-right'] as const;
export type LayoutKind = (typeof LAYOUT_KINDS)[number];

export const SOCIAL_SLOTS = ['top-friends', 'recent-posts', 'guestbook'] as const;
export type SocialSlot = (typeof SOCIAL_SLOTS)[number];
export const SOCIAL_PLACEMENTS = ['before', 'after', 'aside'] as const;

export const SURFACES = ['plain', 'card', 'outlined', 'accent'] as const;
export type Surface = (typeof SURFACES)[number];
export const ALIGNS = ['start', 'center', 'end'] as const;
export type Align = (typeof ALIGNS)[number];
export const WIDTHS = ['narrow', 'normal', 'wide'] as const;
export type Width = (typeof WIDTHS)[number];
export const SECTION_VARIANTS = ['plain', 'quote', 'highlight'] as const;
export type SectionVariant = (typeof SECTION_VARIANTS)[number];
export const SECTION_COLUMNS = ['1', 'auto'] as const;
export type SectionColumns = (typeof SECTION_COLUMNS)[number];
export const LIST_PRESENTATIONS = ['bullets', 'numbered', 'chips'] as const;
export type ListPresentation = (typeof LIST_PRESENTATIONS)[number];
export const FACTS_PRESENTATIONS = ['rows', 'grid'] as const;
export type FactsPresentation = (typeof FACTS_PRESENTATIONS)[number];
export const LINKS_PRESENTATIONS = ['buttons', 'list'] as const;
export type LinksPresentation = (typeof LINKS_PRESENTATIONS)[number];
export const AVATAR_SHAPES = ['none', 'circle', 'rounded', 'square'] as const;
export type AvatarShape = (typeof AVATAR_SHAPES)[number];
export const DIVIDER_STYLES = ['line', 'space', 'dots'] as const;
export type DividerStyle = (typeof DIVIDER_STYLES)[number];

export const SCALES = ['compact', 'normal', 'large'] as const;
export const HEADING_WEIGHTS = [400, 600, 700, 800] as const;
export const HEADING_CASES = ['normal', 'uppercase'] as const;
export const LETTER_SPACINGS = ['tight', 'normal', 'wide'] as const;
export const RADII = [0, 4, 8, 12, 16, 24] as const;
export const BORDER_WIDTHS = [0, 1, 2, 4] as const;
export const BORDER_STYLES = ['solid', 'dashed', 'dotted', 'double'] as const;
export const SPACINGS = ['compact', 'normal', 'relaxed'] as const;
export const SHADOWS = ['none', 'soft', 'strong'] as const;
export const HOVERS = ['none', 'lift', 'accent'] as const;
export const BACKGROUND_KINDS = ['solid', 'linear', 'radial', 'pattern'] as const;
/** Expressive, dependency-free backgrounds drawn with layered CSS gradients (no images or data URIs). */
export const BACKGROUND_PATTERNS = [
  'checker',
  'stars',
  'pinstripe',
  'grid',
  'dots',
  'gingham',
  'diagonal',
] as const;
export type BackgroundPattern = (typeof BACKGROUND_PATTERNS)[number];
export const PATTERN_SCALES = ['small', 'medium', 'large'] as const;
export type PatternScale = (typeof PATTERN_SCALES)[number];

export const COMPONENT_TYPES = [
  'header',
  'about',
  'section',
  'sections',
  'list',
  'facts',
  'links',
  'divider',
] as const;
export type ComponentType = (typeof COMPONENT_TYPES)[number];
/** Components that describe one part of the page and may appear at most once. */
export const UNIQUE_COMPONENT_TYPES = ['header', 'about', 'sections', 'facts'] as const;

/** Human-readable vocabulary shared by prompts and diagnostics, keyed by the exact ids the schema accepts. */
export const LAYOUT_GUIDE: Readonly<Record<LayoutKind, string>> = Object.freeze({
  single: 'one column; no aside region',
  'two-column': 'two responsive columns; an optional aside beside main',
  'sidebar-left': 'sidebar aside on the left of main',
  'sidebar-right': 'sidebar aside on the right of main',
});
export const SURFACE_GUIDE: Readonly<Record<Surface, string>> = Object.freeze({
  plain: 'flat/transparent with no box',
  card: 'surface colour with theme border, radius, shadow and padding',
  outlined: 'transparent box with theme border, radius and padding',
  accent: 'accent background with accentText colour',
});
export const ALIGN_GUIDE: Readonly<Record<Align, string>> = Object.freeze({
  start: 'aligned to the start/inline-start edge',
  center: 'centred',
  end: 'aligned to the end/inline-end edge',
});
export const WIDTH_GUIDE: Readonly<Record<Width, string>> = Object.freeze({
  narrow: 'constrained narrow measure, centred',
  normal: 'normal component width',
  wide: 'full available width',
});
export const SECTION_VARIANT_GUIDE: Readonly<Record<SectionVariant, string>> = Object.freeze({
  plain: 'ordinary section text',
  quote: 'emphasised quotation box with accent border',
  highlight: 'surface panel with thick accent border',
});
export const SECTION_COLUMNS_GUIDE: Readonly<Record<SectionColumns, string>> = Object.freeze({
  '1': 'single column',
  auto: 'responsive multi-column grid when space allows',
});
export const LIST_PRESENTATION_GUIDE: Readonly<Record<ListPresentation, string>> = Object.freeze({
  bullets: 'bulleted list',
  numbered: 'numbered list',
  chips: 'inline rounded chips',
});
export const FACTS_PRESENTATION_GUIDE: Readonly<Record<FactsPresentation, string>> = Object.freeze({
  rows: 'stacked label/value rows',
  grid: 'responsive grid of fact cards',
});
export const LINKS_PRESENTATION_GUIDE: Readonly<Record<LinksPresentation, string>> = Object.freeze({
  buttons: 'inline button-like links',
  list: 'vertical plain link list',
});
export const AVATAR_SHAPE_GUIDE: Readonly<Record<AvatarShape, string>> = Object.freeze({
  none: 'no avatar image',
  circle: 'circular avatar',
  rounded: 'rounded-square avatar',
  square: 'square avatar',
});
export const DIVIDER_STYLE_GUIDE: Readonly<Record<DividerStyle, string>> = Object.freeze({
  line: 'thin horizontal rule; on card/outlined/accent surfaces it becomes a short band',
  space: 'vertical breathing room',
  dots: 'three small centred markers',
});
export const BACKGROUND_KIND_GUIDE: Readonly<Record<(typeof BACKGROUND_KINDS)[number], string>> =
  Object.freeze({
    solid: 'solid palette.background colour',
    linear: 'angled linear gradient with 2-4 colour stops',
    radial: 'top-centred radial glow with 2-4 colour stops',
    pattern: 'lightweight CSS-only tiled pattern using palette.background plus ink',
  });
export const BACKGROUND_PATTERN_GUIDE: Readonly<Record<BackgroundPattern, string>> = Object.freeze({
  checker: 'two-tone checkerboard tiles',
  stars: 'four-point star sparkles',
  pinstripe: 'thin vertical pinstripes',
  grid: 'fine graph-paper lines',
  dots: 'polka dots',
  gingham: 'woven gingham plaid',
  diagonal: 'slanted diagonal stripes',
});
export const PATTERN_SCALE_GUIDE: Readonly<Record<PatternScale, string>> = Object.freeze({
  small: 'small tile spacing',
  medium: 'medium tile spacing',
  large: 'large tile spacing',
});
export const SCALE_GUIDE: Readonly<Record<(typeof SCALES)[number], string>> = Object.freeze({
  compact: 'compact text sizes',
  normal: 'normal text sizes',
  large: 'large display-oriented text sizes',
});
export const HEADING_CASE_GUIDE: Readonly<Record<(typeof HEADING_CASES)[number], string>> =
  Object.freeze({
    normal: 'preserve natural letter case',
    uppercase: 'uppercase headings',
  });
export const LETTER_SPACING_GUIDE: Readonly<Record<(typeof LETTER_SPACINGS)[number], string>> =
  Object.freeze({
    tight: 'tight letter spacing',
    normal: 'normal letter spacing',
    wide: 'wide letter spacing',
  });
export const BORDER_STYLE_GUIDE: Readonly<Record<(typeof BORDER_STYLES)[number], string>> =
  Object.freeze({
    solid: 'continuous border',
    dashed: 'dashed border',
    dotted: 'dotted border',
    double: 'double border',
  });
export const SPACING_GUIDE: Readonly<Record<(typeof SPACINGS)[number], string>> = Object.freeze({
  compact: 'tight spacing and padding',
  normal: 'medium spacing and padding',
  relaxed: 'generous spacing and padding',
});
export const SHADOW_GUIDE: Readonly<Record<(typeof SHADOWS)[number], string>> = Object.freeze({
  none: 'no shadow',
  soft: 'subtle soft shadow',
  strong: 'strong prominent shadow',
});
export const HOVER_GUIDE: Readonly<Record<(typeof HOVERS)[number], string>> = Object.freeze({
  none: 'no hover effect',
  lift: 'cards/components lift with a stronger shadow on hover',
  accent: 'cards/components gain the accent border colour on hover',
});

/** Spacing, scale and shadow tokens. Every value is fixed, so the compiler emits concrete CSS. */
export const SPACING_TOKENS = Object.freeze({
  compact: { gap: '12px', padding: '16px', block: '20px' },
  normal: { gap: '20px', padding: '24px', block: '28px' },
  relaxed: { gap: '32px', padding: '36px', block: '40px' },
});

export const SCALE_TOKENS = Object.freeze({
  compact: { base: '15px', line: '1.5', heading: 'clamp(1.35rem, 1.1rem + 1.1vw, 2rem)' },
  normal: { base: '17px', line: '1.6', heading: 'clamp(1.6rem, 1.25rem + 1.6vw, 2.6rem)' },
  large: { base: '19px', line: '1.7', heading: 'clamp(1.9rem, 1.4rem + 2.2vw, 3.2rem)' },
});

export const SHADOW_TOKENS = Object.freeze({
  none: 'none',
  soft: '0 8px 24px rgba(0, 0, 0, 0.18)',
  strong: '0 16px 48px rgba(0, 0, 0, 0.35)',
});

export const LETTER_SPACING_TOKENS = Object.freeze({
  tight: '-0.01em',
  normal: '0',
  wide: '0.04em',
});

// Every rule the compiler can emit uses one of these selectors. They are exported so tests can
// assert that generated CSS stays within the documented set.
export const SELECTOR_PREFIX = 'os-';
