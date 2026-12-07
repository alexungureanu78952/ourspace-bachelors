import { z } from 'zod';
import { VERSIONS } from '../../contracts/src/policy.js';
import { LAYOUT_KINDS } from './catalog.js';
import type { LayoutKind } from './catalog.js';
import { themeSchema } from './schema.js';
import type { ProfileComponent, ProfileDocument, Theme } from './schema.js';

/** The content a template may place. Only opaque ids and presence flags are needed. */
export interface TemplateCatalog {
  sections: string[];
  lists: string[];
  facts: string[];
  hasLinks: boolean;
  hasAvatar: boolean;
}

export interface TemplateDefinition {
  id: string;
  name: string;
  description: Readonly<Record<'en' | 'ro', string>>;
  defaultTheme: Theme;
  build(catalog: TemplateCatalog, theme: Theme, layout?: LayoutKind): ProfileDocument;
}

export const TEMPLATE_IDS = ['minimal', 'editorial', 'sidebar', 'bold', 'compact'] as const;
export type TemplateId = (typeof TEMPLATE_IDS)[number];

export const PLAN_DENSITIES = ['compact', 'normal', 'airy'] as const;
export type PlanDensity = (typeof PLAN_DENSITIES)[number];

const header = (catalog: TemplateCatalog): ProfileComponent => ({
  type: 'header',
  id: 'header',
  showTagline: true,
  showMood: true,
  avatar: catalog.hasAvatar ? 'circle' : 'none',
});

const about = (heading?: string): ProfileComponent => ({
  type: 'about',
  id: 'about',
  ...(heading ? { heading } : {}),
  style: { surface: 'card' },
});

const sections = (variant: 'plain' | 'quote' | 'highlight' = 'plain'): ProfileComponent => ({
  type: 'sections',
  id: 'sections',
  variant,
  columns: '1',
});

const facts = (contentId: string): ProfileComponent => ({
  type: 'facts',
  id: 'facts',
  contentId,
  presentation: 'rows',
});

const factsComponent = (catalog: TemplateCatalog): ProfileComponent | undefined => {
  const contentId = catalog.facts[0];
  return contentId ? facts(contentId) : undefined;
};

const links = (): ProfileComponent => ({
  type: 'links',
  id: 'links',
  presentation: 'buttons',
});

const list = (
  contentId: string,
  index: number,
  presentation: 'bullets' | 'numbered' | 'chips',
): ProfileComponent => ({
  type: 'list',
  id: 'list-' + String(index + 1),
  contentId,
  presentation,
});

const divider = (): ProfileComponent => ({ type: 'divider', id: 'divider', divider: 'line' });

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
    hasAvatar: false,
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

const CREAM_THEME: Theme = {
  palette: {
    background: '#f7f5f0',
    surface: '#ffffff',
    text: '#1f1c18',
    mutedText: '#5f5a53',
    accent: '#1f5f4a',
    accentText: '#ffffff',
    border: '#d9d3c8',
  },
  background: { kind: 'solid' },
  typography: {
    headingFont: 'serif-classic',
    bodyFont: 'system-sans',
    scale: 'normal',
    headingWeight: 700,
    headingCase: 'normal',
    letterSpacing: 'normal',
  },
  shape: { radius: 12, borderWidth: 1, borderStyle: 'solid' },
  spacing: 'normal',
  shadow: 'soft',
  hover: 'lift',
};

const SLATE_THEME: Theme = {
  palette: {
    background: '#eef2f4',
    surface: '#ffffff',
    text: '#17212b',
    mutedText: '#55606b',
    accent: '#1d4e89',
    accentText: '#ffffff',
    border: '#c7d2da',
  },
  background: {
    kind: 'linear',
    angle: 160,
    stops: [
      { color: '#eef2f4', at: 0 },
      { color: '#dce7ee', at: 100 },
    ],
  },
  typography: {
    headingFont: 'serif-modern',
    bodyFont: 'humanist-sans',
    scale: 'normal',
    headingWeight: 600,
    headingCase: 'normal',
    letterSpacing: 'normal',
  },
  shape: { radius: 8, borderWidth: 1, borderStyle: 'solid' },
  spacing: 'relaxed',
  shadow: 'soft',
  hover: 'accent',
};

const INK_THEME: Theme = {
  palette: {
    background: '#141413',
    surface: '#1e1d1b',
    text: '#f5f2ea',
    mutedText: '#b8b1a6',
    accent: '#ffd166',
    accentText: '#1a1a1a',
    border: '#3a3733',
  },
  background: {
    kind: 'radial',
    stops: [
      { color: '#262420', at: 0 },
      { color: '#141413', at: 100 },
    ],
  },
  typography: {
    headingFont: 'geometric-sans',
    bodyFont: 'system-sans',
    scale: 'large',
    headingWeight: 800,
    headingCase: 'uppercase',
    letterSpacing: 'wide',
  },
  shape: { radius: 0, borderWidth: 2, borderStyle: 'solid' },
  spacing: 'normal',
  shadow: 'strong',
  hover: 'lift',
};

const PAPER_THEME: Theme = {
  palette: {
    background: '#fbfbf9',
    surface: '#ffffff',
    text: '#20201e',
    mutedText: '#5c5c58',
    accent: '#7a3e1d',
    accentText: '#ffffff',
    border: '#e2e1dc',
  },
  background: { kind: 'solid' },
  typography: {
    headingFont: 'slab',
    bodyFont: 'serif-classic',
    scale: 'compact',
    headingWeight: 700,
    headingCase: 'normal',
    letterSpacing: 'tight',
  },
  shape: { radius: 4, borderWidth: 1, borderStyle: 'solid' },
  spacing: 'compact',
  shadow: 'none',
  hover: 'none',
};

const MIST_THEME: Theme = {
  palette: {
    background: '#f2f6f7',
    surface: '#ffffff',
    text: '#1b2a2f',
    mutedText: '#53666c',
    accent: '#2a6f74',
    accentText: '#ffffff',
    border: '#cfdde0',
  },
  background: { kind: 'solid' },
  typography: {
    headingFont: 'rounded',
    bodyFont: 'system-sans',
    scale: 'normal',
    headingWeight: 600,
    headingCase: 'normal',
    letterSpacing: 'normal',
  },
  shape: { radius: 24, borderWidth: 0, borderStyle: 'solid' },
  spacing: 'compact',
  shadow: 'none',
  hover: 'accent',
};

export const TEMPLATES: readonly TemplateDefinition[] = [
  {
    id: 'minimal',
    name: 'Minimal',
    description: {
      en: 'A quiet single column: header, bio, sections and links, with very little decoration.',
      ro: 'O coloană simplă: antet, bio, secțiuni și linkuri, cu puțină decorațiune.',
    },
    defaultTheme: CREAM_THEME,
    build: (catalog, theme, layout) => {
      const main: ProfileComponent[] = [header(catalog), about()];
      if (catalog.sections.length > 0) main.push(sections());
      for (const [index, id] of catalog.lists.slice(0, 2).entries())
        main.push(list(id, index, 'bullets'));
      const factsBlock = factsComponent(catalog);
      if (factsBlock) main.push(factsBlock);
      if (catalog.hasLinks) main.push(links());
      return document('single', main, [], theme, layout);
    },
  },
  {
    id: 'editorial',
    name: 'Editorial',
    description: {
      en: 'A magazine-like column with a divider, serif headings and a calm reading rhythm.',
      ro: 'O coloană de revistă, cu separator, titluri serif și ritm de lectură calm.',
    },
    defaultTheme: PAPER_THEME,
    build: (catalog, theme, layout) => {
      const main: ProfileComponent[] = [header(catalog), about('About'), divider()];
      if (catalog.sections.length > 0) main.push(sections());
      for (const [index, id] of catalog.lists.slice(0, 2).entries())
        main.push(list(id, index, 'numbered'));
      const factsBlock = factsComponent(catalog);
      if (factsBlock) main.push(factsBlock);
      if (catalog.hasLinks) main.push(links());
      return document('single', main, [], theme, layout);
    },
  },
  {
    id: 'sidebar',
    name: 'Sidebar',
    description: {
      en: 'A reading column with facts and links in a side panel; good for profiles with lots of detail.',
      ro: 'O coloană de lectură cu fapte și linkuri într-un panou lateral; bună pentru profiluri detaliate.',
    },
    defaultTheme: SLATE_THEME,
    build: (catalog, theme, layout) => {
      const main: ProfileComponent[] = [header(catalog), about('About')];
      if (catalog.sections.length > 0) main.push(sections());
      for (const [index, id] of catalog.lists.slice(0, 2).entries())
        main.push(list(id, index, 'bullets'));
      const aside: ProfileComponent[] = [];
      const factsBlock = factsComponent(catalog);
      if (factsBlock) aside.push(factsBlock);
      if (catalog.hasLinks) aside.push(links());
      return document('sidebar-right', main, aside, theme, layout);
    },
  },
  {
    id: 'bold',
    name: 'Bold',
    description: {
      en: 'A high-contrast dark page with uppercase headings, an accent block and strong spacing.',
      ro: 'O pagină întunecată cu contrast puternic, titluri majuscule și spațiere generoasă.',
    },
    defaultTheme: INK_THEME,
    build: (catalog, theme, layout) => {
      const main: ProfileComponent[] = [header(catalog), about('About'), divider()];
      if (catalog.sections.length > 0) main.push(sections('highlight'));
      for (const [index, id] of catalog.lists.slice(0, 2).entries())
        main.push(list(id, index, 'chips'));
      const factsBlock = factsComponent(catalog);
      if (factsBlock) main.push(factsBlock);
      if (catalog.hasLinks) main.push(links());
      return document('single', main, [], theme, layout);
    },
  },
  {
    id: 'compact',
    name: 'Compact',
    description: {
      en: 'A dense card layout for short profiles: facts and lists first, then sections and links.',
      ro: 'Un aspect dens, pe carduri, pentru profiluri scurte: fapte și liste întâi, apoi secțiuni și linkuri.',
    },
    defaultTheme: MIST_THEME,
    build: (catalog, theme, layout) => {
      const main: ProfileComponent[] = [header(catalog), about()];
      const factsBlock = factsComponent(catalog);
      if (factsBlock) main.push(factsBlock);
      for (const [index, id] of catalog.lists.slice(0, 2).entries())
        main.push(list(id, index, 'chips'));
      if (catalog.sections.length > 0) main.push(sections());
      if (catalog.hasLinks) main.push(links());
      return document('single', main, [], theme, layout);
    },
  },
];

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

/** A plan keeps the model inside templates, a theme vocabulary and a small arrangement space. */
export const planSchema = z.strictObject({
  template: z.enum(TEMPLATE_IDS),
  theme: themeSchema,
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
  return template.build(catalog, applyDensity(plan.theme, plan.density), plan.layout);
}
