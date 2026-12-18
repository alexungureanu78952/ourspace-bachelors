import { compileDocument } from '../../../runtime/document/src/compile.js';
import { contrastRatio } from '../../../runtime/document/src/contrast.js';
import { documentSchema } from '../../../runtime/document/src/schema.js';
import type { ProfileComponent, ProfileDocument } from '../../../runtime/document/src/schema.js';
import {
  TEMPLATES,
  buildTemplateDocument,
  catalogFromContent,
} from '../../../runtime/document/src/templates.js';
import type { ProfileContent } from '@/shared/api/types';

export const POLL_MS = 1000;
export const POLL_LIMIT = 120;
export const GENERATION_POLL_MS = 1500;
export const GENERATION_POLL_LIMIT = 400;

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
export const UNIQUE_TYPES = new Set<ComponentType>(['header', 'about', 'sections', 'facts']);

export type EditorTab = 'styles' | 'layout' | 'component' | 'theme' | 'ai';
export type Region = 'main' | 'aside';

export function compileSafely(document: ProfileDocument): {
  tree: ReturnType<typeof compileDocument>['tree'] | null;
  css: string;
  error: string;
} {
  try {
    return { ...compileDocument(document), error: '' };
  } catch (caught) {
    return {
      tree: null,
      css: '',
      error: caught instanceof Error ? caught.message : 'Invalid document.',
    };
  }
}

export function stableJson(value: unknown): string {
  if (Array.isArray(value)) return '[' + value.map(stableJson).join(',') + ']';
  if (value !== null && typeof value === 'object') {
    const record = value as Record<string, unknown>;
    return (
      '{' +
      Object.keys(record)
        .sort()
        .map((key) => JSON.stringify(key) + ':' + stableJson(record[key]))
        .join(',') +
      '}'
    );
  }
  return JSON.stringify(value) ?? 'null';
}

export function templateForDocument(
  document: ProfileDocument,
  content: ProfileContent,
): string | undefined {
  const catalog = catalogFromContent(content);
  const target = stableJson(document);
  return TEMPLATES.find(
    (template) =>
      stableJson(buildTemplateDocument(template, catalog, template.defaultTheme)) === target,
  )?.id;
}

export function defaultDocument(content: ProfileContent): ProfileDocument {
  const main: ProfileComponent[] = [
    {
      type: 'header',
      id: 'header',
      showTagline: true,
      showMood: true,
      avatar: content.avatar ? 'circle' : 'none',
    },
    { type: 'about', id: 'about', heading: 'About', style: { surface: 'card' } },
  ];
  for (const section of content.sections)
    main.push({
      type: 'section',
      id: 'sec-' + section.id,
      contentId: section.id,
      variant: 'plain',
    });
  for (const list of content.lists)
    main.push({ type: 'list', id: 'list-' + list.id, contentId: list.id, presentation: 'chips' });
  for (const facts of content.facts)
    main.push({
      type: 'facts',
      id: 'facts-' + facts.id,
      contentId: facts.id,
      presentation: 'rows',
    });
  if (content.links.length > 0) main.push({ type: 'links', id: 'links', presentation: 'buttons' });
  return {
    schemaVersion: 'profile-document-v1',
    theme: {
      palette: {
        background: '#101322',
        surface: '#1c2138',
        text: '#f2f4ff',
        mutedText: '#b6bdd6',
        accent: '#5ad1a5',
        accentText: '#062216',
        border: '#38405e',
      },
      background: { kind: 'solid' },
      typography: {
        headingFont: 'serif-modern',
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
    },
    layout: { kind: 'single', regions: { main }, socialSlots: [] },
  };
}

export function normalizeDocument(value: unknown, content: ProfileContent): ProfileDocument {
  const parsed = documentSchema.safeParse(value);
  if (!parsed.success) return defaultDocument(content);
  // Older or AI-produced documents may repeat a component that is unique by design. Keep the first.
  const seen = new Set<string>();
  const unique = (components: ProfileComponent[]): ProfileComponent[] =>
    components.filter((component) => {
      if (!UNIQUE_TYPES.has(component.type)) return true;
      if (seen.has(component.type)) return false;
      seen.add(component.type);
      return true;
    });
  return {
    ...parsed.data,
    layout: {
      ...parsed.data.layout,
      regions: {
        main: unique(parsed.data.layout.regions.main),
        ...(parsed.data.layout.regions.aside
          ? { aside: unique(parsed.data.layout.regions.aside) }
          : {}),
      },
    },
  };
}

export function contrastWarnings(document: ProfileDocument): string[] {
  const { palette, background } = document.theme;
  const warnings: string[] = [];
  const check = (foreground: string, color: string, text: string): void => {
    const ratio = contrastRatio(foreground, color);
    if (ratio < 4.5) warnings.push(`${text}: ${ratio.toFixed(2)}:1`);
  };
  check(palette.text, palette.surface, 'Text on surface');
  check(palette.mutedText, palette.surface, 'Muted text on surface');
  check(palette.accentText, palette.accent, 'Accent text on accent');
  if (background.kind === 'solid' || background.kind === 'pattern')
    check(palette.text, palette.background, 'Text on background');
  else
    for (const stop of background.stops) check(palette.text, stop.color, 'Text on background stop');
  return warnings;
}

export function newId(prefix: string): string {
  return (prefix + '-' + Math.random().toString(36).slice(2, 8)).slice(0, 40);
}

export function componentSummary(component: ProfileComponent, content: ProfileContent): string {
  switch (component.type) {
    case 'header':
      return content.displayName;
    case 'about':
      return component.heading || content.bio.slice(0, 48) || 'Bio';
    case 'section':
      return (
        content.sections.find((item) => item.id === component.contentId)?.heading ??
        component.contentId
      );
    case 'sections':
      return `${content.sections.length} section${content.sections.length === 1 ? '' : 's'}`;
    case 'list':
      return (
        content.lists.find((item) => item.id === component.contentId)?.title ?? component.contentId
      );
    case 'facts': {
      const facts = content.facts.find((item) => item.id === component.contentId);
      return facts?.items[0]?.label ?? facts?.id ?? component.contentId;
    }
    case 'links':
      return `${content.links.length} link${content.links.length === 1 ? '' : 's'}`;
    case 'divider':
      return component.divider;
  }
}

export function createComponent(type: ComponentType, content: ProfileContent): ProfileComponent {
  const base = { id: newId(type), style: {} } as const;
  switch (type) {
    case 'header':
      return { ...base, type, showTagline: true, showMood: true, avatar: 'none' };
    case 'about':
      return { ...base, type, heading: 'About' };
    case 'sections':
      return { ...base, type, variant: 'plain', columns: '1' };
    case 'divider':
      return { ...base, type, divider: 'line' };
    case 'section':
      return {
        ...base,
        type,
        contentId: content.sections[0]?.id ?? '',
        variant: 'plain',
      };
    case 'list':
      return {
        ...base,
        type,
        contentId: content.lists[0]?.id ?? '',
        presentation: 'bullets',
      };
    case 'facts':
      return {
        ...base,
        type,
        contentId: content.facts[0]?.id ?? '',
        presentation: 'rows',
      };
    case 'links':
      return { ...base, type, presentation: 'buttons' };
  }
}
