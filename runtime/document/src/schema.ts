import { z } from 'zod';
import { LIMITS, VERSIONS } from '../../contracts/src/policy.js';
import {
  ALIGNS,
  AVATAR_SHAPES,
  BACKGROUND_KINDS,
  BACKGROUND_PATTERNS,
  BORDER_STYLES,
  BORDER_WIDTHS,
  COMPONENT_TYPES,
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
  SECTION_COLUMNS,
  SECTION_VARIANTS,
  SHADOWS,
  SOCIAL_PLACEMENTS,
  SOCIAL_SLOTS,
  SPACINGS,
  SURFACES,
  WIDTHS,
} from './catalog.js';

export const COMPONENT_ID_PATTERN = '^[a-z0-9-]{1,' + String(LIMITS.componentIdChars) + '}$';
const hex = z
  .string()
  .regex(/^#[0-9a-f]{6}$/)
  .describe('Hex colour in #rrggbb form.');
const componentId = z
  .string()
  .regex(new RegExp(COMPONENT_ID_PATTERN))
  .describe('Unique component identifier.');
const contentId = z
  .string()
  .regex(new RegExp(COMPONENT_ID_PATTERN))
  .describe('Identifier of a matching item from the content catalog.');
const heading = z
  .string()
  .min(1)
  .max(LIMITS.decorativeHeading)
  .describe('Short decorative heading.');

export const componentStyleSchema = z
  .strictObject({
    surface: z.enum(SURFACES).optional().describe('Box/surface treatment.'),
    align: z.enum(ALIGNS).optional().describe('Horizontal alignment of the component.'),
    width: z.enum(WIDTHS).optional().describe('Max-width treatment of the component.'),
  })
  .describe(
    'Optional per-component style overrides; omitted fields default to plain/start/normal.',
  );

const common = { id: componentId, style: componentStyleSchema.optional() };

export const headerComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('header'),
    showTagline: z.boolean().describe("Show the creator's tagline when content has one."),
    showMood: z.boolean().describe("Show the creator's mood when content has one."),
    avatar: z
      .enum(AVATAR_SHAPES)
      .describe(
        'Avatar shape; use a non-none shape only when the content catalog contains {"type":"avatar","id":"avatar"}.',
      ),
  })
  .describe('The single h1 header with display name, optional tagline/mood and optional avatar.');
export const aboutComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('about'),
    heading: heading.optional(),
  })
  .describe('The bio paragraph block with an optional decorative heading.');
export const sectionComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('section'),
    contentId: contentId.describe('Section item id from the content catalog.'),
    variant: z.enum(SECTION_VARIANTS).describe('Visual treatment of the section item.'),
  })
  .describe('One individual section item from the content catalog.');
export const sectionsComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('sections'),
    variant: z.enum(SECTION_VARIANTS).describe('Visual treatment applied to the section items.'),
    columns: z.enum(SECTION_COLUMNS).describe('Column layout for the section items.'),
  })
  .describe('Every remaining section item rendered as a group.');
export const listComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('list'),
    contentId: contentId.describe('List item id from the content catalog.'),
    presentation: z.enum(LIST_PRESENTATIONS).describe('Visual list presentation.'),
  })
  .describe('One list item from the content catalog.');
export const factsComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('facts'),
    contentId: contentId.describe('Facts item id from the content catalog.'),
    presentation: z.enum(FACTS_PRESENTATIONS).describe('Visual facts presentation.'),
  })
  .describe('The facts group from the content catalog.');
export const linksComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('links'),
    heading: heading.optional(),
    presentation: z.enum(LINKS_PRESENTATIONS).describe('Visual link presentation.'),
  })
  .describe(
    'External links block; renders every external link and the destination host. Include only when the content catalog has a links entry.',
  );
export const dividerComponentSchema = z
  .strictObject({
    ...common,
    type: z.literal('divider'),
    divider: z.enum(DIVIDER_STYLES).describe('Divider style; independent of its surface.'),
  })
  .describe('Decorative separation between page parts.');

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
  slot: z.enum(SOCIAL_SLOTS).describe('Social slot name.'),
  placement: z.enum(SOCIAL_PLACEMENTS).describe('Where the slot is placed.'),
});
export type SocialSlotPlacement = z.infer<typeof socialSlotSchema>;

export const layoutSchema = z.strictObject({
  kind: z.enum(LAYOUT_KINDS).describe('Page layout.'),
  regions: z
    .strictObject({
      main: z
        .array(componentSchema)
        .max(LIMITS.components)
        .describe('Components in the main reading column, in order.'),
      aside: z
        .array(componentSchema)
        .max(LIMITS.components)
        .optional()
        .describe('Components in the aside region; only for layouts that have an aside.'),
    })
    .describe('Components placed in the main and optional aside regions.'),
  socialSlots: z
    .array(socialSlotSchema)
    .max(SOCIAL_SLOTS.length)
    .describe('Social slot placements; keep [] for now.'),
});
export type ProfileLayout = z.infer<typeof layoutSchema>;

export const paletteSchema = z
  .strictObject({
    background: hex.describe('Page background and pattern fallback colour.'),
    surface: hex.describe('Card and panel surface colour.'),
    text: hex.describe('Primary text colour.'),
    mutedText: hex.describe('Secondary/muted text colour.'),
    accent: hex.describe('Accent/action colour.'),
    accentText: hex.describe('Text colour placed on the accent colour.'),
    border: hex.describe('Border colour.'),
  })
  .describe('Semantic colour palette.');
export type Palette = z.infer<typeof paletteSchema>;

export const gradientStopSchema = z.strictObject({
  color: hex.describe('Stop colour.'),
  at: z.number().int().min(0).max(100).describe('Stop position from 0 to 100 (percent).'),
});
export const backgroundSchema = z.discriminatedUnion('kind', [
  z.strictObject({ kind: z.literal('solid') }).describe('Solid fill using palette.background.'),
  z
    .strictObject({
      kind: z.literal('linear'),
      angle: z.number().int().min(0).max(359).describe('Gradient angle in degrees.'),
      stops: z.array(gradientStopSchema).min(2).max(4).describe('Two to four colour stops.'),
    })
    .describe('Angled linear gradient.'),
  z
    .strictObject({
      kind: z.literal('radial'),
      stops: z.array(gradientStopSchema).min(2).max(4).describe('Two to four colour stops.'),
    })
    .describe('Top-centred radial glow.'),
  z
    .strictObject({
      kind: z.literal('pattern'),
      pattern: z.enum(BACKGROUND_PATTERNS).describe('Tile pattern name.'),
      ink: hex.describe('Pattern ink colour.'),
      scale: z.enum(PATTERN_SCALES).describe('Pattern tile scale.'),
    })
    .describe('Lightweight CSS-only tiled background pattern.'),
]);
export const typographySchema = z.strictObject({
  headingFont: z.enum(FONT_IDS).describe('Font for headings.'),
  bodyFont: z.enum(FONT_IDS).describe('Font for body copy.'),
  scale: z.enum(SCALES).describe('Overall text scale.'),
  headingWeight: z
    .union([z.literal(400), z.literal(600), z.literal(700), z.literal(800)])
    .describe('Heading font weight.'),
  headingCase: z.enum(HEADING_CASES).describe('Heading letter case.'),
  letterSpacing: z.enum(LETTER_SPACINGS).describe('Letter spacing.'),
});
export const shapeSchema = z.strictObject({
  radius: z
    .union([z.literal(0), z.literal(4), z.literal(8), z.literal(12), z.literal(16), z.literal(24)])
    .describe('Corner radius in pixels.'),
  borderWidth: z
    .union([z.literal(0), z.literal(1), z.literal(2), z.literal(4)])
    .describe('Border width in pixels.'),
  borderStyle: z.enum(BORDER_STYLES).describe('Border line style.'),
});
export const themeSchema = z
  .strictObject({
    palette: paletteSchema,
    background: backgroundSchema,
    typography: typographySchema,
    shape: shapeSchema,
    spacing: z.enum(SPACINGS).describe('Spacing and padding rhythm.'),
    shadow: z.enum(SHADOWS).describe('Card/component shadow strength.'),
    hover: z.enum(HOVERS).describe('Hover interaction effect.'),
  })
  .describe('Complete visual theme.');
export type Theme = z.infer<typeof themeSchema>;

export const documentSchema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.document),
  theme: themeSchema,
  layout: layoutSchema,
});
export type ProfileDocument = z.infer<typeof documentSchema>;

export const DOCUMENT_VOCABULARY = Object.freeze({
  componentTypes: COMPONENT_TYPES,
  layouts: LAYOUT_KINDS,
  surfaces: SURFACES,
  aligns: ALIGNS,
  widths: WIDTHS,
  sectionVariants: SECTION_VARIANTS,
  sectionColumns: SECTION_COLUMNS,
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
