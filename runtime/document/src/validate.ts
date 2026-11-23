import type { z } from 'zod';
import { ContractError } from '../../contracts/src/diagnostics.js';
import { LIMITS, VERSIONS } from '../../contracts/src/policy.js';
import type { ProfileDataV2, ProfileTreeV2 } from '../../contracts/src/schemas.js';
import { validateTreeV2 } from '../../validation/src/contracts.js';
import { validateCssV2 } from '../../validation/src/css.js';
import { contrastRatio, MIN_TEXT_CONTRAST } from './contrast.js';
import { compileDocument } from './compile.js';
import type { CompiledProfile } from './compile.js';
import { documentSchema } from './schema.js';
import type { ProfileComponent, ProfileDocument } from './schema.js';

export interface DocumentDiagnostic {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  path: string;
  recommendation: string;
}

export type DocumentValidation =
  | {
      ok: true;
      document: ProfileDocument;
      tree: ProfileTreeV2;
      css: string;
      diagnostics: DocumentDiagnostic[];
    }
  | { ok: false; diagnostics: DocumentDiagnostic[] };

const error = (
  code: string,
  message: string,
  path: string,
  recommendation = 'Adjust the document to the profile-document-v1 catalog.',
): DocumentDiagnostic => ({ code, severity: 'error', message, path, recommendation });

const warning = (
  code: string,
  message: string,
  path: string,
  recommendation: string,
): DocumentDiagnostic => ({ code, severity: 'warning', message, path, recommendation });

function zodPath(issue: { path: PropertyKey[] }): string {
  return '/' + issue.path.map(String).join('/');
}

function schemaDiagnostics(result: z.ZodSafeParseResult<ProfileDocument>): DocumentDiagnostic[] {
  if (result.success) return [];
  return result.error.issues.slice(0, 50).map((issue) => {
    if (issue.code === 'unrecognized_keys')
      return error(
        'DOCUMENT_UNKNOWN_FIELD',
        'Unknown field: ' + issue.keys.join(', '),
        zodPath(issue),
        'Remove the field; unknown fields are rejected, never ignored.',
      );
    return error('DOCUMENT_INVALID', issue.message, zodPath(issue));
  });
}

function components(document: ProfileDocument): { component: ProfileComponent; path: string }[] {
  const main = document.layout.regions.main.map((component, index) => ({
    component,
    path: '/layout/regions/main/' + String(index),
  }));
  const aside = (document.layout.regions.aside ?? []).map((component, index) => ({
    component,
    path: '/layout/regions/aside/' + String(index),
  }));
  return [...main, ...aside];
}

function referenceDiagnostics(
  document: ProfileDocument,
  data: ProfileDataV2,
): DocumentDiagnostic[] {
  const ids = new Map<string, Set<string>>([
    ['section', new Set(data.sections.map((item) => item.id))],
    ['list', new Set(data.lists.map((item) => item.id))],
    ['facts', new Set(data.facts.map((item) => item.id))],
  ]);
  const diagnostics: DocumentDiagnostic[] = [];
  for (const { component, path } of components(document)) {
    if (!('contentId' in component)) continue;
    const collection = component.type === 'section' ? 'section' : component.type;
    if (!ids.get(collection)?.has(component.contentId))
      diagnostics.push(
        error(
          'DOCUMENT_CONTENT_MISSING',
          'No ' + collection + ' content item has the identifier ' + component.contentId + '.',
          path + '/contentId',
          'Reference an existing content item, or remove the component.',
        ),
      );
  }
  return diagnostics;
}

function semanticDiagnostics(document: ProfileDocument): DocumentDiagnostic[] {
  const diagnostics: DocumentDiagnostic[] = [];
  const all = components(document);
  if (all.length > LIMITS.components)
    diagnostics.push(
      error(
        'DOCUMENT_TOO_MANY_COMPONENTS',
        'At most ' + String(LIMITS.components) + ' components are allowed.',
        '/layout/regions',
        'Remove or merge some components.',
      ),
    );
  const ids = new Set<string>();
  for (const { component, path } of all) {
    if (ids.has(component.id))
      diagnostics.push(
        error('DOCUMENT_DUPLICATE_ID', 'Component identifiers must be unique.', path + '/id'),
      );
    ids.add(component.id);
  }
  // These components describe one thing on the page, so a second copy is ambiguous rather than creative.
  for (const [type, code, message] of [
    [
      'header',
      'DOCUMENT_MULTIPLE_HEADERS',
      'A document has at most one header so it can have exactly one h1.',
    ],
    ['about', 'DOCUMENT_MULTIPLE_ABOUT', 'A document has at most one about component.'],
    ['sections', 'DOCUMENT_MULTIPLE_SECTIONS', 'A document has at most one sections component.'],
    ['facts', 'DOCUMENT_MULTIPLE_FACTS', 'A document has at most one facts component.'],
  ] as const) {
    const matches = all.filter(({ component }) => component.type === type);
    for (const duplicate of matches.slice(1))
      diagnostics.push(error(code, message, duplicate.path));
  }
  if (document.layout.kind === 'single' && (document.layout.regions.aside ?? []).length > 0)
    diagnostics.push(
      error(
        'DOCUMENT_ASIDE_NOT_ALLOWED',
        'The single layout has no aside region.',
        '/layout/regions/aside',
        'Use a two-column or sidebar layout, or move the components into main.',
      ),
    );
  const slots = new Set<string>();
  for (const [index, slot] of document.layout.socialSlots.entries()) {
    if (slots.has(slot.slot))
      diagnostics.push(
        error(
          'DOCUMENT_DUPLICATE_SLOT',
          'A social slot can only be placed once.',
          '/layout/socialSlots/' + String(index),
        ),
      );
    slots.add(slot.slot);
    if (slot.placement === 'aside' && document.layout.kind === 'single')
      diagnostics.push(
        error(
          'DOCUMENT_SLOT_ASIDE',
          'An aside social slot needs a layout with an aside region.',
          '/layout/socialSlots/' + String(index),
        ),
      );
  }
  for (const { component, path } of all)
    if (component.type === 'header' && component.avatar !== 'none')
      diagnostics.push(
        error(
          'DOCUMENT_AVATAR_UNAVAILABLE',
          'Profile pictures are not available yet; set avatar to "none".',
          path + '/avatar',
          'Use avatar "none" until the profile picture capability is enabled.',
        ),
      );
  return diagnostics;
}

function contrastDiagnostics(document: ProfileDocument): DocumentDiagnostic[] {
  const { palette, background } = document.theme;
  const diagnostics: DocumentDiagnostic[] = [];
  const check = (foreground: string, color: string, path: string, label: string): void => {
    const ratio = contrastRatio(foreground, color);
    if (ratio < MIN_TEXT_CONTRAST)
      diagnostics.push(
        warning(
          'CONTRAST_LOW',
          label + ': ' + ratio.toFixed(2) + ':1 (needs ' + String(MIN_TEXT_CONTRAST) + ':1).',
          path,
          'Choose a lighter or darker color; low contrast is allowed but hard to read.',
        ),
      );
  };
  check(palette.text, palette.surface, '/theme/palette/text', 'Text on surface');
  check(palette.mutedText, palette.surface, '/theme/palette/mutedText', 'Muted text on surface');
  check(palette.accentText, palette.accent, '/theme/palette/accentText', 'Accent text on accent');
  if (background.kind === 'solid') {
    check(palette.text, palette.background, '/theme/palette/text', 'Text on background');
  } else {
    for (const [index, stop] of background.stops.entries())
      check(
        palette.text,
        stop.color,
        '/theme/background/stops/' + String(index) + '/color',
        'Text on background stop',
      );
  }
  return diagnostics;
}

function fromContractError(caught: ContractError): DocumentDiagnostic[] {
  return caught.diagnostics.map((item) => error(item.code, item.message, '$', item.recommendation));
}

/**
 * Validates a document, checks content references and budgets, and compiles it.
 * Contrast findings are warnings and never block a build (PROFILE_DOCUMENT_SPEC.md section 6).
 */
export function validateDocument(value: unknown, data?: ProfileDataV2): DocumentValidation {
  const parsed = documentSchema.safeParse(value);
  const diagnostics = schemaDiagnostics(parsed);
  if (!parsed.success) return { ok: false, diagnostics };
  const document = parsed.data;
  diagnostics.push(...semanticDiagnostics(document));
  if (data) diagnostics.push(...referenceDiagnostics(document, data));
  if (diagnostics.some((item) => item.severity === 'error')) return { ok: false, diagnostics };

  let compiled: CompiledProfile;
  try {
    compiled = compileDocument(document);
    validateTreeV2(compiled.tree);
    validateCssV2(compiled.css);
  } catch (caught) {
    if (caught instanceof ContractError)
      return { ok: false, diagnostics: [...diagnostics, ...fromContractError(caught)] };
    throw caught;
  }
  return {
    ok: true,
    document,
    tree: compiled.tree,
    css: compiled.css,
    diagnostics: [...diagnostics, ...contrastDiagnostics(document)],
  };
}

/** Parse only the document shape, without content or compilation. Used by editors and schema export. */
export function parseDocument(value: unknown): ProfileDocument {
  return documentSchema.parse(value);
}

export const DOCUMENT_VERSIONS = Object.freeze({
  document: VERSIONS.document,
  compiler: VERSIONS.compiler,
});
