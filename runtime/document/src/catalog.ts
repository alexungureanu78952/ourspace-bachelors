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
} as const);
export type FontId = keyof typeof FONT_STACKS;

export const FONT_IDS = Object.keys(FONT_STACKS) as FontId[];

export const LAYOUT_KINDS = ['single', 'two-column', 'sidebar-left', 'sidebar-right'] as const;
export type LayoutKind = (typeof LAYOUT_KINDS)[number];

export const SOCIAL_SLOTS = ['top-friends', 'recent-posts', 'guestbook'] as const;
export type SocialSlot = (typeof SOCIAL_SLOTS)[number];
export const SOCIAL_PLACEMENTS = ['before', 'after', 'aside'] as const;

export const SURFACES = ['plain', 'card', 'outlined', 'accent'] as const;
export const ALIGNS = ['start', 'center', 'end'] as const;
export const WIDTHS = ['narrow', 'normal', 'wide'] as const;
export const SECTION_VARIANTS = ['plain', 'quote', 'highlight'] as const;
export const LIST_PRESENTATIONS = ['bullets', 'numbered', 'chips'] as const;
export const FACTS_PRESENTATIONS = ['rows', 'grid'] as const;
export const LINKS_PRESENTATIONS = ['buttons', 'list'] as const;
export const AVATAR_SHAPES = ['none', 'circle', 'rounded', 'square'] as const;
export const DIVIDER_STYLES = ['line', 'space', 'dots'] as const;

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
export const BACKGROUND_KINDS = ['solid', 'linear', 'radial'] as const;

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
