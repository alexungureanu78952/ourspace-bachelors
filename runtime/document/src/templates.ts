import { z } from 'zod';
import { VERSIONS } from '../../contracts/src/policy.js';
import { LAYOUT_KINDS } from './catalog.js';
import type { LayoutKind, Surface } from './catalog.js';
import { themeSchema } from './schema.js';
import type { ProfileComponent, ProfileDocument, Theme } from './schema.js';
import { STYLE_CATALOG, TEMPLATE_IDS } from './style-catalog.js';
import type { StyleComposition, StylePreset } from './style-catalog.js';

export { TEMPLATE_CATEGORIES, TEMPLATE_IDS } from './style-catalog.js';
export type { TemplateCategory, TemplateId } from './style-catalog.js';
export { COMPOSITION_GUIDE, STYLE_CATALOG, describeComposition } from './style-catalog.js';

/** The content a template may place. Only opaque ids and presence flags are needed. */
export interface TemplateCatalog {
  sections: string[];
  lists: string[];
  facts: string[];
  hasLinks: boolean;
  hasAvatar: boolean;
}

export interface TemplateDefinition extends StylePreset {
  build(catalog: TemplateCatalog, theme: Theme, layout?: LayoutKind): ProfileDocument;
}

export const PLAN_DENSITIES = ['compact', 'normal', 'airy'] as const;
export type PlanDensity = (typeof PLAN_DENSITIES)[number];

const surface = (value: Surface): { surface: Surface } => ({ surface: value });

const header = (catalog: TemplateCatalog, recipe: StyleComposition): ProfileComponent => ({
  type: 'header',
  id: 'header',
  showTagline: true,
  showMood: true,
  avatar: catalog.hasAvatar ? recipe.avatar : 'none',
  style: { ...surface(recipe.headerSurface), align: recipe.headerAlign },
});

const about = (recipe: StyleComposition): ProfileComponent => ({
  type: 'about',
  id: 'about',
  ...(recipe.aboutHeading ? { heading: recipe.aboutHeading } : {}),
  style: surface(recipe.aboutSurface),
});

const sections = (recipe: StyleComposition): ProfileComponent => ({
  type: 'sections',
  id: 'sections',
  variant: recipe.sectionVariant,
  columns: recipe.sectionsColumns,
  style: surface(recipe.contentSurface),
});

const facts = (contentId: string, recipe: StyleComposition): ProfileComponent => ({
  type: 'facts',
  id: 'facts',
  contentId,
  presentation: recipe.factsPresentation,
  style: surface(recipe.contentSurface),
});

const factsComponent = (
  catalog: TemplateCatalog,
  recipe: StyleComposition,
): ProfileComponent | undefined => {
  const contentId = catalog.facts[0];
  return contentId ? facts(contentId, recipe) : undefined;
};

const links = (recipe: StyleComposition): ProfileComponent => ({
  type: 'links',
  id: 'links',
  presentation: recipe.linksPresentation,
  style: surface(recipe.contentSurface),
});

const list = (contentId: string, index: number, recipe: StyleComposition): ProfileComponent => ({
  type: 'list',
  id: 'list-' + String(index + 1),
  contentId,
  presentation: recipe.listPresentation,
  style: surface(recipe.contentSurface),
});

const divider = (recipe: StyleComposition): ProfileComponent | undefined =>
  recipe.divider
    ? {
        type: 'divider',
        id: 'divider',
        divider: recipe.divider.type,
        style: surface(recipe.divider.surface),
      }
    : undefined;

function document(
  baseKind: LayoutKind,
  main: ProfileComponent[],
  aside: ProfileComponent[],
  theme: Theme,
  layout?: LayoutKind,
): ProfileDocument {
  const kind = layout ?? baseKind;
  if (kind === 'single') {
    return {
      schemaVersion: VERSIONS.document,
      theme,
      layout: { kind, regions: { main: [...main, ...aside] }, socialSlots: [] },
    };
  }

  return {
    schemaVersion: VERSIONS.document,
    theme,
    layout: {
      kind,
      regions: aside.length > 0 ? { main, aside } : { main },
      socialSlots: [],
    },
  };
}

export function catalogFromContent(content: {
  sections?: readonly { id: string }[];
  lists?: readonly { id: string }[];
  facts?: readonly { id: string }[];
  links?: readonly unknown[] | null;
  avatar?: unknown;
}): TemplateCatalog {
  return {
    sections: (content.sections ?? []).map((item) => item.id),
    lists: (content.lists ?? []).map((item) => item.id),
    facts: (content.facts ?? []).map((item) => item.id),
    hasLinks: (content.links ?? []).length > 0,
    hasAvatar: Boolean(content.avatar),
  };
}

export function catalogFromItems(items: readonly { type: string; id: string }[]): TemplateCatalog {
  return {
    sections: items.filter((item) => item.type === 'section').map((item) => item.id),
    lists: items.filter((item) => item.type === 'list').map((item) => item.id),
    facts: items.filter((item) => item.type === 'facts').map((item) => item.id),
    hasLinks: items.some((item) => item.type === 'links'),
    hasAvatar: items.some((item) => item.type === 'avatar'),
  };
}

function applyDensity(theme: Theme, density: PlanDensity | undefined): Theme {
  if (!density) return theme;
  if (density === 'compact') {
    return { ...theme, spacing: 'compact', typography: { ...theme.typography, scale: 'compact' } };
  }

  if (density === 'airy') {
    return { ...theme, spacing: 'relaxed', typography: { ...theme.typography, scale: 'large' } };
  }

  return { ...theme, spacing: 'normal', typography: { ...theme.typography, scale: 'normal' } };
}

/** Expand a named recipe into the same closed component vocabulary available to freeform AI. */
function buildStyledDocument(
  preset: StylePreset,
  catalog: TemplateCatalog,
  theme: Theme,
  layout?: LayoutKind,
): ProfileDocument {
  const recipe = preset.composition;
  const main: ProfileComponent[] = [header(catalog, recipe), about(recipe)];
  const factsBlock = factsComponent(catalog, recipe);
  const linksBlock = catalog.hasLinks ? links(recipe) : undefined;
  const listBlocks = catalog.lists
    .slice(0, 2)
    .map((contentId, index) => list(contentId, index, recipe));
  const sectionsBlock = catalog.sections.length > 0 ? sections(recipe) : undefined;
  const dividerBlock = divider(recipe);

  if (recipe.factsFirst) {
    if (factsBlock && !recipe.aside) main.push(factsBlock);
    main.push(...listBlocks);
    if (sectionsBlock) main.push(sectionsBlock);
  } else {
    if (dividerBlock) main.push(dividerBlock);
    if (sectionsBlock) main.push(sectionsBlock);
    main.push(...listBlocks);
    if (factsBlock && !recipe.aside) main.push(factsBlock);
  }
  if (linksBlock && !recipe.aside) main.push(linksBlock);

  const aside: ProfileComponent[] = [];
  if (recipe.aside) {
    if (factsBlock) aside.push(factsBlock);
    if (linksBlock) aside.push(linksBlock);
  }
  return document(recipe.layout, main, aside, theme, layout);
}

export const TEMPLATES: readonly TemplateDefinition[] = STYLE_CATALOG.map((preset) => ({
  ...preset,
  build: (catalog: TemplateCatalog, theme: Theme, layout?: LayoutKind) =>
    buildStyledDocument(preset, catalog, theme, layout),
}));

export function getTemplate(id: string | null | undefined): TemplateDefinition | undefined {
  return TEMPLATES.find((template) => template.id === id);
}

export function buildTemplateDocument(
  template: TemplateDefinition,
  catalog: TemplateCatalog,
  theme: Theme = template.defaultTheme,
  layout?: LayoutKind,
): ProfileDocument {
  return template.build(catalog, theme, layout);
}

/**
 * A plan keeps the model inside named style recipes. Omitting theme reuses the preset exactly;
 * supplying one deliberately customizes it. Both forms remain backward compatible with v1 plans.
 */
export const planSchema = z.strictObject({
  template: z.enum(TEMPLATE_IDS),
  theme: themeSchema.optional(),
  layout: z.enum(LAYOUT_KINDS).optional(),
  density: z.enum(PLAN_DENSITIES).optional(),
});
export type DesignPlan = z.infer<typeof planSchema>;

export const rankedPlansSchema = z.strictObject({
  candidates: z.array(planSchema).min(2).max(3),
});
export type RankedPlans = z.infer<typeof rankedPlansSchema>;

export function expandPlan(plan: DesignPlan, catalog: TemplateCatalog): ProfileDocument {
  const template = getTemplate(plan.template);
  if (!template) throw new Error('Unknown template.');
  const selectedTheme = plan.theme ?? template.defaultTheme;
  return template.build(catalog, applyDensity(selectedTheme, plan.density), plan.layout);
}
