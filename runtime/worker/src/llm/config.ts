import { readFileSync } from 'node:fs';
import { AnthropicProvider } from './anthropic.js';
import { OpenAiCompatibleProvider } from './openai-compatible.js';
import type { ModelProvider } from './provider.js';

export const DEFAULT_ANTHROPIC_MODEL = 'claude-opus-5-5';

export type GenerationTarget = 'document' | 'code';

/** document is the default target (PROFILE_DOCUMENT_SPEC.md); code stays behind GENERATION_TARGET=code. */
export function generationTarget(env: NodeJS.ProcessEnv = process.env): GenerationTarget {
  const value = (env.GENERATION_TARGET ?? 'document').trim();
  if (value !== 'document' && value !== 'code')
    throw new Error('GENERATION_TARGET must be document or code.');
  return value;
}

/**
 * Builds the configured provider from the environment, or returns undefined when generation is disabled
 * (LLM_PROVIDER unset or "none"). Switching provider is configuration only:
 *
 *   LLM_PROVIDER            anthropic | openai-compatible | none
 *   LLM_MODEL               model id (anthropic default: claude-opus-5-5; required for openai-compatible)
 *   LLM_BASE_URL            API base URL (required for openai-compatible, optional override for anthropic)
 *   LLM_API_KEY_FILE        file containing the key (optional only for openai-compatible local servers)
 *   LLM_TIMEOUT_MS          per-call timeout, default 90000
 *   LLM_STRUCTURED_OUTPUT   openai-compatible: json_schema (default) | json_object | none
 *   LLM_MAX_TOKENS_PARAM    openai-compatible: max_tokens (default) | max_completion_tokens
 *   LLM_JSON_STRICT         openai-compatible: on (default) | off for schemas with optional fields
 *   GENERATION_TARGET       document (default) | code
 *   LLM_EFFORT              anthropic: low | medium | high | xhigh | max (default: model default)
 *   LLM_FALLBACKS           anthropic: default (server-side refusal fallback, the default) | off
 */
export function providerFromEnvironment(
  env: NodeJS.ProcessEnv = process.env,
): ModelProvider | undefined {
  const kind = (env.LLM_PROVIDER ?? '').trim();
  if (kind === '' || kind === 'none') return undefined;
  const timeoutMs = positive(env.LLM_TIMEOUT_MS, 90_000, 'LLM_TIMEOUT_MS');
  const apiKey = env.LLM_API_KEY_FILE
    ? readFileSync(env.LLM_API_KEY_FILE, 'utf8').trim()
    : undefined;
  if (env.LLM_API_KEY_FILE && !apiKey) throw new Error('LLM_API_KEY_FILE is empty.');

  if (kind === 'anthropic') {
    if (!apiKey) throw new Error('LLM_API_KEY_FILE is required for the anthropic provider.');
    const effort = oneOf(
      env.LLM_EFFORT,
      ['low', 'medium', 'high', 'xhigh', 'max'] as const,
      'LLM_EFFORT',
    );
    const fallbacks = oneOf(
      env.LLM_FALLBACKS ?? 'default',
      ['default', 'off'] as const,
      'LLM_FALLBACKS',
    );
    return new AnthropicProvider({
      apiKey,
      model: env.LLM_MODEL?.trim() || DEFAULT_ANTHROPIC_MODEL,
      timeoutMs,
      ...(env.LLM_BASE_URL ? { baseUrl: httpsOrLocal(env.LLM_BASE_URL) } : {}),
      ...(effort ? { effort } : {}),
      ...(fallbacks === 'default' ? { fallbacks } : {}),
    });
  }
  if (kind === 'openai-compatible') {
    const model = env.LLM_MODEL?.trim();
    if (!model) throw new Error('LLM_MODEL is required for the openai-compatible provider.');
    if (!env.LLM_BASE_URL)
      throw new Error('LLM_BASE_URL is required for the openai-compatible provider.');
    return new OpenAiCompatibleProvider({
      baseUrl: httpsOrLocal(env.LLM_BASE_URL),
      model,
      timeoutMs,
      ...(apiKey ? { apiKey } : {}),
      structuredOutput:
        oneOf(
          env.LLM_STRUCTURED_OUTPUT,
          ['json_schema', 'json_object', 'none'] as const,
          'LLM_STRUCTURED_OUTPUT',
        ) ?? 'json_schema',
      maxTokensParam:
        oneOf(
          env.LLM_MAX_TOKENS_PARAM,
          ['max_tokens', 'max_completion_tokens'] as const,
          'LLM_MAX_TOKENS_PARAM',
        ) ?? 'max_tokens',
      jsonStrict: env.LLM_JSON_STRICT !== 'off',
    });
  }
  throw new Error(`Unknown LLM_PROVIDER "${kind}". Use anthropic, openai-compatible or none.`);
}

function positive(value: string | undefined, fallback: number, name: string): number {
  if (value === undefined || value === '') return fallback;
  const parsed = Number(value);
  if (!Number.isInteger(parsed) || parsed <= 0)
    throw new Error(`${name} must be a positive integer.`);
  return parsed;
}

function oneOf<T extends string>(
  value: string | undefined,
  allowed: readonly T[],
  name: string,
): T | undefined {
  if (value === undefined || value === '') return undefined;
  if (!(allowed as readonly string[]).includes(value))
    throw new Error(`${name} must be one of ${allowed.join(', ')}.`);
  return value as T;
}

/** Keys travel to this URL, so plain HTTP is accepted only for a server on the same machine. */
function httpsOrLocal(value: string): string {
  const url = new URL(value);
  const local = ['localhost', '127.0.0.1', '[::1]', 'host.docker.internal'].includes(url.hostname);
  if (url.protocol !== 'https:' && !(url.protocol === 'http:' && local)) {
    throw new Error('LLM_BASE_URL must use HTTPS (plain HTTP only for a local server).');
  }
  return value;
}
