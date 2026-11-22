import { z } from 'zod';
import { ProviderError } from '../llm/provider.js';
import type { ModelProvider, StructuredResult } from '../llm/provider.js';
import type { GenerationClaim, GenerationReport, WorkerDiagnostic } from '../protocol.js';
import { OUTPUT_SCHEMA, PROMPT_VERSION, systemPrompt, userPrompt } from './prompt.js';

/** Upper bound for one reply; includes reasoning tokens on providers that bill them as output. */
export const MAX_OUTPUT_TOKENS = 16_000;

const replySchema = z.object({ layout: z.string().min(1), styles: z.string() }).strict();

const diagnostic = (code: string, message: string, recommendation: string): WorkerDiagnostic => ({
  code,
  severity: 'error',
  message,
  path: '',
  recommendation,
});

const UNUSABLE: Record<'truncated' | 'malformed' | 'empty', WorkerDiagnostic> = {
  truncated: diagnostic(
    'OUTPUT_TRUNCATED',
    'The reply was cut off before it was complete.',
    'Produce a more compact layout and stylesheet.',
  ),
  malformed: diagnostic(
    'OUTPUT_FORMAT',
    'The reply was not a valid JSON object.',
    'Reply with only the JSON object {"layout": ..., "styles": ...}.',
  ),
  empty: diagnostic('OUTPUT_EMPTY', 'The reply was empty.', 'Reply with the complete JSON object.'),
};

/**
 * Makes one model call for a claimed generation step and turns the outcome into the report Profiles expects.
 * Never throws for provider or output problems: those are reported so the run can retry, repair or stop.
 */
export async function generateStep(
  provider: ModelProvider,
  claim: GenerationClaim,
  signal: AbortSignal,
): Promise<GenerationReport> {
  const base = {
    fencingToken: claim.fencingToken,
    provider: provider.name,
    model: provider.model,
    promptVersion: PROMPT_VERSION,
  };
  const prompt = userPrompt({
    description: claim.prompt,
    ...(claim.previousSource
      ? {
          previous: {
            layout: claim.previousSource.files['Profile.tsx'],
            styles: claim.previousSource.files['styles.css'],
          },
        }
      : {}),
    feedback: claim.feedback,
  });

  let result: StructuredResult;
  try {
    result = await provider.generateObject({
      system: systemPrompt(),
      user: prompt,
      output: OUTPUT_SCHEMA,
      maxOutputTokens: Math.max(1, Math.min(MAX_OUTPUT_TOKENS, claim.remainingTokens)),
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
  const parsed = replySchema.safeParse(result.value);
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
