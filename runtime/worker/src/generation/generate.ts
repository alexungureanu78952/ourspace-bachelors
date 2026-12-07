import { z } from 'zod';
import { themeSchema, documentSchema } from '../../../document/src/schema.js';
import type { ProfileDocument } from '../../../document/src/schema.js';
import {
  buildTemplateDocument,
  catalogFromItems,
  expandPlan,
  getTemplate,
  planSchema,
  rankedPlansSchema,
} from '../../../document/src/templates.js';
import { validateDocument } from '../../../document/src/validate.js';
import type { GenerationClaim, GenerationReport, WorkerDiagnostic } from '../protocol.js';
import type { GenerationTarget } from '../llm/config.js';
import { ProviderError } from '../llm/provider.js';
import type { ModelProvider, StructuredResult } from '../llm/provider.js';
import {
  DOCUMENT_OUTPUT_SCHEMA,
  DOCUMENT_PROMPT_VERSION,
  documentSystemPrompt,
  documentUserPrompt,
  OUTPUT_SCHEMA,
  PLAN_OUTPUT_SCHEMA,
  PLAN_PROMPT_VERSION,
  PROMPT_VERSION,
  RANKED_OUTPUT_SCHEMA,
  RANKED_PROMPT_VERSION,
  REPAIR_PROMPT_VERSION,
  THEME_OUTPUT_SCHEMA,
  THEME_PROMPT_VERSION,
  planSystemPrompt,
  planUserPrompt,
  rankedSystemPrompt,
  rankedUserPrompt,
  repairSystemPrompt,
  systemPrompt,
  themeSystemPrompt,
  themeUserPrompt,
  userPrompt,
} from './prompt.js';

/** Upper bound for one reply; includes reasoning tokens on providers that bill them as output. */
export const MAX_OUTPUT_TOKENS = 16_000;

const codeReplySchema = z.object({ layout: z.string().min(1), styles: z.string() }).strict();

const diagnostic = (
  code: string,
  message: string,
  recommendation: string,
  path = '',
): WorkerDiagnostic => ({ code, severity: 'error', message, path, recommendation });

const UNUSABLE: Record<'truncated' | 'malformed' | 'empty', WorkerDiagnostic> = {
  truncated: diagnostic(
    'OUTPUT_TRUNCATED',
    'The reply was cut off before it was complete.',
    'Produce a more compact layout and theme.',
  ),
  malformed: diagnostic(
    'OUTPUT_FORMAT',
    'The reply was not a valid JSON object.',
    'Reply with only the JSON object requested by the prompt.',
  ),
  empty: diagnostic('OUTPUT_EMPTY', 'The reply was empty.', 'Reply with the complete JSON object.'),
};

interface GenerationRequest {
  system: string;
  user: string;
  output: typeof DOCUMENT_OUTPUT_SCHEMA;
  promptVersion: string;
}

interface Candidate {
  document: ProfileDocument;
  json: string;
  warnings: number;
  diagnostics: WorkerDiagnostic[];
}

function previousDocument(claim: GenerationClaim): unknown {
  const previousJson = claim.previousSource?.files['profile.json'];
  if (previousJson === undefined) return undefined;
  try {
    return JSON.parse(previousJson) as unknown;
  } catch {
    return undefined;
  }
}

function documentRequest(claim: GenerationClaim): GenerationRequest {
  return {
    system: claim.mode === 'repair' ? repairSystemPrompt() : documentSystemPrompt(),
    user: documentUserPrompt({
      description: claim.prompt,
      content: claim.content,
      ...(previousDocument(claim) !== undefined
        ? { previousDocument: previousDocument(claim) }
        : {}),
      feedback: claim.feedback,
    }),
    output: DOCUMENT_OUTPUT_SCHEMA,
    promptVersion: claim.mode === 'repair' ? REPAIR_PROMPT_VERSION : DOCUMENT_PROMPT_VERSION,
  };
}

function planRequest(claim: GenerationClaim): GenerationRequest {
  return {
    system: planSystemPrompt(),
    user: planUserPrompt({
      description: claim.prompt,
      content: claim.content,
      feedback: claim.feedback,
    }),
    output: PLAN_OUTPUT_SCHEMA,
    promptVersion: PLAN_PROMPT_VERSION,
  };
}

function themeRequest(claim: GenerationClaim): GenerationRequest {
  return {
    system: themeSystemPrompt(claim.templateId ?? ''),
    user: themeUserPrompt({
      description: claim.prompt,
      content: claim.content,
      feedback: claim.feedback,
    }),
    output: THEME_OUTPUT_SCHEMA,
    promptVersion: THEME_PROMPT_VERSION,
  };
}

function rankedRequest(claim: GenerationClaim): GenerationRequest {
  return {
    system: rankedSystemPrompt(),
    user: rankedUserPrompt({
      description: claim.prompt,
      content: claim.content,
      feedback: claim.feedback,
    }),
    output: RANKED_OUTPUT_SCHEMA,
    promptVersion: RANKED_PROMPT_VERSION,
  };
}

function codeRequest(claim: GenerationClaim): {
  system: string;
  user: string;
  output: typeof OUTPUT_SCHEMA;
  promptVersion: string;
} {
  return {
    system: systemPrompt(),
    user: userPrompt({
      description: claim.prompt,
      ...(claim.previousSource
        ? {
            previous: {
              layout: claim.previousSource.files['Profile.tsx'] ?? '',
              styles: claim.previousSource.files['styles.css'] ?? '',
            },
          }
        : {}),
      feedback: claim.feedback,
    }),
    output: OUTPUT_SCHEMA,
    promptVersion: PROMPT_VERSION,
  };
}

/** The ids a document may reference, by collection type. */
function catalogIds(claim: GenerationClaim): Map<string, Set<string>> {
  const map = new Map<string, Set<string>>([
    ['section', new Set()],
    ['list', new Set()],
    ['facts', new Set()],
  ]);
  for (const item of claim.content) map.get(item.type)?.add(item.id);
  return map;
}

function unknownReferences(document: ProfileDocument, claim: GenerationClaim): WorkerDiagnostic[] {
  const ids = catalogIds(claim);
  const diagnostics: WorkerDiagnostic[] = [];
  const visit = (components: readonly unknown[], path: string): void => {
    for (const [index, raw] of components.entries()) {
      if (raw === null || typeof raw !== 'object') continue;
      const component = raw as { type?: unknown; contentId?: unknown };
      if (typeof component.contentId === 'string') {
        const type = component.type === 'section' ? 'section' : component.type;
        if (!ids.get(String(type))?.has(component.contentId))
          diagnostics.push(
            diagnostic(
              'DOCUMENT_CONTENT_MISSING',
              `No ${String(type)} content item has the identifier "${component.contentId}".`,
              'Use only ids from the content catalog, or remove the component.',
              path + '/' + String(index) + '/contentId',
            ),
          );
      }
    }
  };
  visit(document.layout.regions.main, '/layout/regions/main');
  visit(document.layout.regions.aside ?? [], '/layout/regions/aside');
  return diagnostics;
}

function validateCandidate(
  value: unknown,
  claim: GenerationClaim,
): { ok: true; candidate: Candidate } | { ok: false; diagnostics: WorkerDiagnostic[] } {
  const parsed = documentSchema.safeParse(value);
  if (!parsed.success) {
    const issue = parsed.error.issues[0];
    return {
      ok: false,
      diagnostics: [
        diagnostic(
          'DOCUMENT_INVALID',
          issue?.message ?? 'The reply does not match profile-document-v1.',
          'Follow the document shape and allowed values exactly.',
          issue?.path ? '/' + issue.path.map(String).join('/') : '',
        ),
      ],
    };
  }

  const references = unknownReferences(parsed.data, claim);
  if (references.length > 0) return { ok: false, diagnostics: references };

  const validated = validateDocument(parsed.data);
  if (!validated.ok) {
    return {
      ok: false,
      diagnostics: validated.diagnostics
        .filter((item) => item.severity === 'error')
        .map((item) => ({ ...item })),
    };
  }

  const json = JSON.stringify(parsed.data);
  if (Buffer.byteLength(json, 'utf8') > 32_768) {
    return {
      ok: false,
      diagnostics: [
        diagnostic(
          'DOCUMENT_TOO_LARGE',
          'The document exceeds the source size limit.',
          'Use fewer components or a more compact theme.',
        ),
      ],
    };
  }

  return {
    ok: true,
    candidate: {
      document: parsed.data,
      json,
      warnings: validated.diagnostics.filter((item) => item.severity === 'warning').length,
      diagnostics: validated.diagnostics.map((item) => ({ ...item })),
    },
  };
}

function scoreCandidate(candidate: Candidate, claim: GenerationClaim): number {
  const components = [
    ...candidate.document.layout.regions.main,
    ...(candidate.document.layout.regions.aside ?? []),
  ];
  const types = new Set(components.map((component) => component.type));
  let score = 100 - candidate.warnings * 20 - components.length;
  if (
    claim.content.some((item) => item.type === 'section') &&
    (types.has('sections') || types.has('section'))
  )
    score += 30;
  if (claim.content.some((item) => item.type === 'list') && types.has('list')) score += 30;
  if (claim.content.some((item) => item.type === 'facts') && types.has('facts')) score += 30;
  if (claim.content.some((item) => item.type === 'links') && types.has('links')) score += 20;
  return score;
}

function candidateReport(
  base: Record<string, unknown>,
  candidate: Candidate,
  alternatives?: string[],
): GenerationReport {
  return {
    ...base,
    outcome: 'candidate',
    transient: false,
    diagnostics: candidate.diagnostics,
    authoring: 'document',
    files: { 'profile.json': candidate.json },
    ...(alternatives && alternatives.length > 1 ? { alternatives } : {}),
  } as GenerationReport;
}

function expandTemplateCandidate(
  value: unknown,
  claim: GenerationClaim,
):
  | { ok: true; candidate: Candidate; alternatives?: string[] }
  | { ok: false; diagnostics: WorkerDiagnostic[] } {
  const catalog = catalogFromItems(claim.content);
  if (claim.mode === 'theme') {
    const parsed = themeSchema.safeParse(value);
    if (!parsed.success) {
      const issue = parsed.error.issues[0];
      return {
        ok: false,
        diagnostics: [
          diagnostic(
            'THEME_INVALID',
            issue?.message ?? 'The reply does not match the theme vocabulary.',
            'Use only the listed theme values.',
            issue?.path ? '/' + issue.path.map(String).join('/') : '',
          ),
        ],
      };
    }

    const template = getTemplate(claim.templateId);
    if (!template) {
      return {
        ok: false,
        diagnostics: [
          diagnostic(
            'TEMPLATE_UNKNOWN',
            'The selected template is not available.',
            'Choose a template from the catalog.',
          ),
        ],
      };
    }

    return validateCandidate(buildTemplateDocument(template, catalog, parsed.data), claim);
  }

  if (claim.mode === 'plan') {
    const parsed = planSchema.safeParse(value);
    if (!parsed.success) {
      const issue = parsed.error.issues[0];
      return {
        ok: false,
        diagnostics: [
          diagnostic(
            'PLAN_INVALID',
            issue?.message ?? 'The reply does not match the plan shape.',
            'Use one template id, a complete theme and only the listed placement values.',
            issue?.path ? '/' + issue.path.map(String).join('/') : '',
          ),
        ],
      };
    }

    return validateCandidate(expandPlan(parsed.data, catalog), claim);
  }

  const parsed = rankedPlansSchema.safeParse(value);
  if (!parsed.success) {
    const issue = parsed.error.issues[0];
    return {
      ok: false,
      diagnostics: [
        diagnostic(
          'RANKED_INVALID',
          issue?.message ?? 'The reply does not contain 2-3 valid plans.',
          'Return an object with a candidates array of 2-3 plans.',
          issue?.path ? '/' + issue.path.map(String).join('/') : '',
        ),
      ],
    };
  }

  const candidates = parsed.data.candidates.map((plan) => expandPlan(plan, catalog));
  const validated = candidates.map((document) => validateCandidate(document, claim));
  const valid = validated
    .map((result, index) => ({ result, index }))
    .filter(
      (item): item is { result: { ok: true; candidate: Candidate }; index: number } =>
        item.result.ok,
    )
    .map((item) => ({ ...item.result.candidate, index: item.index }))
    .sort((left, right) => {
      const difference = scoreCandidate(right, claim) - scoreCandidate(left, claim);
      return difference !== 0 ? difference : left.index - right.index;
    });

  if (valid.length > 0) {
    const best = valid[0]!;
    return { ok: true, candidate: best, alternatives: valid.map((item) => item.json) };
  }

  return {
    ok: false,
    diagnostics: validated.flatMap((result) => (result.ok ? [] : result.diagnostics)).slice(0, 20),
  };
}

/**
 * Makes one model call for a claimed generation step and turns the outcome into the report Profiles expects.
 * Never throws for provider or output problems: those are reported so the run can retry, repair or stop.
 */
export async function generateStep(
  provider: ModelProvider,
  claim: GenerationClaim,
  signal: AbortSignal,
  target: GenerationTarget = 'document',
): Promise<GenerationReport> {
  const mode = claim.mode ?? 'document';
  if (target === 'code' && mode !== 'document') {
    return report(
      claim,
      provider,
      { system: '', user: '', output: OUTPUT_SCHEMA, promptVersion: PROMPT_VERSION },
      {
        outcome: 'invalid_output',
        transient: false,
        diagnostics: [
          diagnostic(
            'GENERATION_MODE',
            'This generation mode needs the document runtime.',
            'Use the full-document mode or switch the worker to the document target.',
          ),
        ],
      },
    );
  }

  if (mode === 'repair' && previousDocument(claim) === undefined) {
    return report(
      claim,
      provider,
      {
        system: '',
        user: '',
        output: DOCUMENT_OUTPUT_SCHEMA,
        promptVersion: REPAIR_PROMPT_VERSION,
      },
      {
        outcome: 'invalid_output',
        transient: false,
        diagnostics: [
          diagnostic(
            'REPAIR_BASE_MISSING',
            'Repair mode needs a current page to repair.',
            'Open the current page and try again.',
          ),
        ],
      },
    );
  }

  const request =
    target === 'code'
      ? codeRequest(claim)
      : mode === 'theme'
        ? themeRequest(claim)
        : mode === 'plan'
          ? planRequest(claim)
          : mode === 'ranked'
            ? rankedRequest(claim)
            : documentRequest(claim);

  const base = {
    fencingToken: claim.fencingToken,
    provider: provider.name,
    model: provider.model,
    promptVersion: request.promptVersion,
  };
  let result: StructuredResult;
  try {
    result = await provider.generateObject({
      system: request.system,
      user: request.user,
      output: request.output,
      maxOutputTokens: Math.max(1, Math.min(MAX_OUTPUT_TOKENS, claim.remainingTokens)),
      sessionId: claim.runId,
      signal,
    });
  } catch (error) {
    const failure =
      error instanceof ProviderError
        ? error
        : new ProviderError('PROVIDER_ERROR', 'Unexpected provider failure.', false);
    return {
      ...base,
      outcome: 'provider_error',
      transient: failure.transient,
      inputTokens: failure.usage.inputTokens,
      outputTokens: failure.usage.outputTokens,
      latencyMs: 0,
      diagnostics: [diagnostic(failure.code, failure.message, recommendationFor(failure))],
    };
  }

  const usage = {
    // The provider names the model that answered (it may differ after a fallback); keep it a safe label.
    model: result.model.replace(/[^\x20-\x7e]/g, '').slice(0, 100) || provider.model,
    inputTokens: result.usage.inputTokens,
    outputTokens: result.usage.outputTokens,
    latencyMs: result.latencyMs,
  };
  if (result.kind === 'unusable') {
    return {
      ...base,
      ...usage,
      outcome: 'invalid_output',
      transient: false,
      diagnostics: [UNUSABLE[result.reason]],
    };
  }

  if (target === 'code') {
    const parsed = codeReplySchema.safeParse(result.value);
    if (!parsed.success) {
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
        diagnostics: [UNUSABLE.malformed],
      };
    }
    return {
      ...base,
      ...usage,
      outcome: 'candidate',
      transient: false,
      diagnostics: [],
      authoring: 'code',
      files: { 'Profile.tsx': parsed.data.layout, 'styles.css': parsed.data.styles },
    };
  }

  if (mode === 'document' || mode === 'repair') {
    const validated = validateCandidate(result.value, claim);
    if (!validated.ok) {
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
        diagnostics: validated.diagnostics,
      };
    }

    return candidateReport({ ...base, ...usage }, validated.candidate);
  }

  const expanded = expandTemplateCandidate(result.value, claim);
  if (!expanded.ok) {
    return {
      ...base,
      ...usage,
      outcome: 'invalid_output',
      transient: false,
      diagnostics: expanded.diagnostics,
    };
  }

  return candidateReport({ ...base, ...usage }, expanded.candidate, expanded.alternatives);
}

function report(
  claim: GenerationClaim,
  provider: ModelProvider,
  request: GenerationRequest,
  outcome: Pick<GenerationReport, 'outcome' | 'transient' | 'diagnostics'>,
): GenerationReport {
  return {
    fencingToken: claim.fencingToken,
    provider: provider.name,
    model: provider.model,
    promptVersion: request.promptVersion,
    inputTokens: 0,
    outputTokens: 0,
    latencyMs: 0,
    ...outcome,
  };
}

function recommendationFor(error: ProviderError): string {
  switch (error.code) {
    case 'PROVIDER_AUTH':
      return 'Check the configured API key and model access.';
    case 'PROVIDER_REFUSAL':
      return 'Rephrase the description.';
    case 'PROVIDER_BAD_REQUEST':
      return 'Check the configured model and provider settings.';
    default:
      return 'Try again later.';
  }
}
