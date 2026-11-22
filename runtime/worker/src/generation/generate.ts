import { z } from 'zod';
import { validateDocument } from '../../../document/src/validate.js';
import { documentSchema } from '../../../document/src/schema.js';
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
  PROMPT_VERSION,
  systemPrompt,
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

function documentRequest(claim: GenerationClaim): {
  system: string;
  user: string;
  output: typeof DOCUMENT_OUTPUT_SCHEMA;
  promptVersion: string;
} {
  let previousDocument: unknown;
  const previousJson = claim.previousSource?.files['profile.json'];
  if (previousJson !== undefined) {
    try {
      previousDocument = JSON.parse(previousJson) as unknown;
    } catch {
      previousDocument = undefined;
    }
  }
  return {
    system: documentSystemPrompt(),
    user: documentUserPrompt({
      description: claim.prompt,
      content: claim.content,
      ...(previousDocument !== undefined ? { previousDocument } : {}),
      feedback: claim.feedback,
    }),
    output: DOCUMENT_OUTPUT_SCHEMA,
    promptVersion: DOCUMENT_PROMPT_VERSION,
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

function unknownReferences(
  document: z.infer<typeof documentSchema>,
  claim: GenerationClaim,
): WorkerDiagnostic[] {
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
  const request = target === 'document' ? documentRequest(claim) : codeRequest(claim);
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

  if (target === 'document') {
    const parsed = documentSchema.safeParse(result.value);
    if (!parsed.success) {
      const issue = parsed.error.issues[0];
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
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
    if (references.length > 0)
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
        diagnostics: references,
      };

    const validated = validateDocument(parsed.data);
    if (!validated.ok) {
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
        diagnostics: validated.diagnostics
          .filter((item) => item.severity === 'error')
          .map((item) => ({ ...item })),
      };
    }

    const document = JSON.stringify(parsed.data);
    if (Buffer.byteLength(document, 'utf8') > 32_768)
      return {
        ...base,
        ...usage,
        outcome: 'invalid_output',
        transient: false,
        diagnostics: [
          diagnostic(
            'DOCUMENT_TOO_LARGE',
            'The document exceeds the source size limit.',
            'Use fewer components or a more compact theme.',
          ),
        ],
      };

    return {
      ...base,
      ...usage,
      outcome: 'candidate',
      transient: false,
      diagnostics: [],
      authoring: 'document',
      files: { 'profile.json': document },
    };
  }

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
