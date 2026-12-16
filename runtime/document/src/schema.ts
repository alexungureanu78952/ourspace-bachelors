import { z } from 'zod';
import { LIMITS, VERSIONS } from '../../contracts/src/policy.js';
import {
  ALIGNS,
  AVATAR_SHAPES,
  BACKGROUND_KINDS,
  BACKGROUND_PATTERNS,
  BORDER_STYLES,
  BORDER_WIDTHS,
  DIVIDER_STYLES,
  FACTS_PRESENTATIONS,
  FONT_IDS,
  HEADING_CASES,
  HEADING_WEIGHTS,
  HOVERS,
  LAYOUT_KINDS,
  LETTER_SPACINGS,
  LINKS_PRESENTATIONS,
  LIST_PRESENTATIONS,
  PATTERN_SCALES,
  RADII,
  SCALES,
  SECTION_VARIANTS,
  SHADOWS,
  SOCIAL_PLACEMENTS,
  SOCIAL_SLOTS,
  SPACINGS,
  SURFACES,
  WIDTHS,
} from './catalog.js';

const hex = z.string().regex(/^#[0-9a-f]{6}$/);
const componentId = z.string().regex(/^[a-z0-9-]{1,40}$/);
const heading = z.string().min(1).max(LIMITS.decorativeHeading);

export const componentStyleSchema = z.strictObject({
  surface: z.enum(SURFACES).optional(),
  align: z.enum(ALIGNS).optional(),
  width: z.enum(WIDTHS).optional(),
});

const common = { id: componentId, style: componentStyleSchema.optional() };

export const headerComponentSchema = z.strictObject({
  ...common,
  type: z.literal('header'),
  showTagline: z.boolean(),
  showMood: z.boolean(),
  avatar: z.enum(AVATAR_SHAPES),
});
export const aboutComponentSchema = z.strictObject({
  ...common,
  type: z.literal('about'),
  heading: heading.optional(),
});
export const sectionComponentSchema = z.strictObject({
  ...common,
  type: z.literal('section'),
  contentId: componentId,
  variant: z.enum(SECTION_VARIANTS),
});
export const sectionsComponentSchema = z.strictObject({
  ...common,
  type: z.literal('sections'),
  variant: z.enum(SECTION_VARIANTS),
  columns: z.enum(['1', 'auto']),
});
export const listComponentSchema = z.strictObject({
  ...common,
  type: z.literal('list'),
  contentId: componentId,
  presentation: z.enum(LIST_PRESENTATIONS),
});
export const factsComponentSchema = z.strictObject({
  ...common,
  type: z.literal('facts'),
  contentId: componentId,
  presentation: z.enum(FACTS_PRESENTATIONS),
});
export const linksComponentSchema = z.strictObject({
  ...common,
  type: z.literal('links'),
  heading: heading.optional(),
  presentation: z.enum(LINKS_PRESENTATIONS),
});
export const dividerComponentSchema = z.strictObject({
  ...common,
  type: z.literal('divider'),
  divider: z.enum(DIVIDER_STYLES),
});

export const componentSchema = z.discriminatedUnion('type', [
  headerComponentSchema,
  aboutComponentSchema,
  sectionComponentSchema,
  sectionsComponentSchema,
  listComponentSchema,
  factsComponentSchema,
  linksComponentSchema,
  dividerComponentSchema,
]);
export type ProfileComponent = z.infer<typeof componentSchema>;

export const socialSlotSchema = z.strictObject({
  slot: z.enum(SOCIAL_SLOTS),
  placement: z.enum(SOCIAL_PLACEMENTS),
});
export type SocialSlotPlacement = z.infer<typeof socialSlotSchema>;

export const layoutSchema = z.strictObject({
  kind: z.enum(LAYOUT_KINDS),
  regions: z.strictObject({
    main: z.array(componentSchema).max(LIMITS.components),
    aside: z.array(componentSchema).max(LIMITS.components).optional(),
  }),
  socialSlots: z.array(socialSlotSchema).max(SOCIAL_SLOTS.length),
});

export const paletteSchema = z.strictObject({
  background: hex,
  surface: hex,
  text: hex,
  mutedText: hex,
  accent: hex,
  accentText: hex,
  border: hex,
});
export type Palette = z.infer<typeof paletteSchema>;

export const gradientStopSchema = z.strictObject({
  color: hex,
  at: z.number().int().min(0).max(100),
});
export const backgroundSchema = z.discriminatedUnion('kind', [
  z.strictObject({ kind: z.literal('solid') }),
  z.strictObject({
    kind: z.literal('linear'),
    angle: z.number().int().min(0).max(359),
    stops: z.array(gradientStopSchema).min(2).max(4),
  }),
  z.strictObject({
    kind: z.literal('radial'),
    stops: z.array(gradientStopSchema).min(2).max(4),
  }),
  z.strictObject({
    kind: z.literal('pattern'),
    pattern: z.enum(BACKGROUND_PATTERNS),
    ink: hex,
    scale: z.enum(PATTERN_SCALES),
  }),
]);
export const typographySchema = z.strictObject({
  headingFont: z.enum(FONT_IDS),
  bodyFont: z.enum(FONT_IDS),
  scale: z.enum(SCALES),
  headingWeight: z.union([z.literal(400), z.literal(600), z.literal(700), z.literal(800)]),
  headingCase: z.enum(HEADING_CASES),
  letterSpacing: z.enum(LETTER_SPACINGS),
});
export const shapeSchema = z.strictObject({
  radius: z.union([
    z.literal(0),
    z.literal(4),
    z.literal(8),
    z.literal(12),
    z.literal(16),
    z.literal(24),
  ]),
  borderWidth: z.union([z.literal(0), z.literal(1), z.literal(2), z.literal(4)]),
  borderStyle: z.enum(BORDER_STYLES),
});
export const themeSchema = z.strictObject({
  palette: paletteSchema,
  background: backgroundSchema,
  typography: typographySchema,
  shape: shapeSchema,
  spacing: z.enum(SPACINGS),
  shadow: z.enum(SHADOWS),
  hover: z.enum(HOVERS),
});
export type Theme = z.infer<typeof themeSchema>;

export const documentSchema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.document),
  theme: themeSchema,
  layout: layoutSchema,
});
export type ProfileDocument = z.infer<typeof documentSchema>;

export const DOCUMENT_VOCABULARY = Object.freeze({
  layouts: LAYOUT_KINDS,
  surfaces: SURFACES,
  aligns: ALIGNS,
  widths: WIDTHS,
  sectionVariants: SECTION_VARIANTS,
  listPresentations: LIST_PRESENTATIONS,
  factsPresentations: FACTS_PRESENTATIONS,
  linksPresentations: LINKS_PRESENTATIONS,
  avatarShapes: AVATAR_SHAPES,
  dividerStyles: DIVIDER_STYLES,
  scales: SCALES,
  headingWeights: HEADING_WEIGHTS,
  headingCases: HEADING_CASES,
  letterSpacings: LETTER_SPACINGS,
  radii: RADII,
  borderWidths: BORDER_WIDTHS,
  borderStyles: BORDER_STYLES,
  spacings: SPACINGS,
  shadows: SHADOWS,
  hovers: HOVERS,
  backgrounds: BACKGROUND_KINDS,
  backgroundPatterns: BACKGROUND_PATTERNS,
  patternScales: PATTERN_SCALES,
  fonts: FONT_IDS,
});
