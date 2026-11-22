import Anthropic from '@anthropic-ai/sdk';
import { ProviderError, parseJsonReply } from './provider.js';
import type { ModelProvider, StructuredRequest, StructuredResult, Usage } from './provider.js';

export interface AnthropicOptions {
  apiKey: string;
  model: string;
  baseUrl?: string;
  timeoutMs: number;
  /** output_config.effort; omitted means the model's default. */
  effort?: 'low' | 'medium' | 'high' | 'xhigh' | 'max';
  /** Server-side refusal fallback ("default" routes by refusal category); undefined disables it. */
  fallbacks?: 'default';
  /** Transport override for tests; the SDK uses the global fetch otherwise. */
  fetch?: typeof fetch;
  /** SDK retries for transient failures; the generation run also requeues them itself. */
  maxRetries?: number;
}

const FALLBACK_BETA = 'server-side-fallback-2026-07-01';

/**
 * Anthropic Messages API through the official SDK. JSON is requested with structured outputs
 * (output_config.format json_schema). Thinking is left at the model default (adaptive on current models).
 */
export class AnthropicProvider implements ModelProvider {
  readonly name = 'anthropic';
  readonly model: string;
  private readonly client: Anthropic;

  constructor(private readonly options: AnthropicOptions) {
    this.model = options.model;
    this.client = new Anthropic({
      apiKey: options.apiKey,
      timeout: options.timeoutMs,
      // The generation run requeues transient failures itself; one SDK retry smooths brief blips.
      maxRetries: options.maxRetries ?? 1,
      ...(options.baseUrl ? { baseURL: options.baseUrl } : {}),
      ...(options.fetch ? { fetch: options.fetch } : {}),
    });
  }

  async generateObject(request: StructuredRequest): Promise<StructuredResult> {
    const started = Date.now();
    let response: Anthropic.Beta.BetaMessage;
    try {
      response = await this.client.beta.messages.create(
        {
          model: this.model,
          max_tokens: request.maxOutputTokens,
          system: request.system,
          messages: [{ role: 'user', content: request.user }],
          output_config: {
            format: {
              type: 'json_schema',
              schema: request.output.schema,
            },
            ...(this.options.effort ? { effort: this.options.effort } : {}),
          },
          ...(this.options.fallbacks
            ? { betas: [FALLBACK_BETA], fallbacks: this.options.fallbacks }
            : {}),
        },
        { signal: request.signal },
      );
    } catch (error) {
      throw mapError(error);
    }

    const latencyMs = Date.now() - started;
    const usage: Usage = {
      inputTokens:
        response.usage.input_tokens +
        (response.usage.cache_creation_input_tokens ?? 0) +
        (response.usage.cache_read_input_tokens ?? 0),
      outputTokens: response.usage.output_tokens,
    };
    if (response.stop_reason === 'refusal') {
      throw new ProviderError('PROVIDER_REFUSAL', 'The model declined this request.', false, usage);
    }
    const base = { usage, model: response.model, latencyMs };
    if (response.stop_reason === 'max_tokens')
      return { kind: 'unusable', reason: 'truncated', ...base };
    const text = response.content
      .flatMap((block) => (block.type === 'text' ? [block.text] : []))
      .join('');
    if (text.trim().length === 0) return { kind: 'unusable', reason: 'empty', ...base };
    const parsed = parseJsonReply(text);
    return parsed.ok
      ? { kind: 'json', value: parsed.value, ...base }
      : { kind: 'unusable', reason: 'malformed', ...base };
  }
}

function mapError(error: unknown): ProviderError {
  // Most specific first; typed SDK classes, never message matching.
  if (error instanceof Anthropic.APIUserAbortError) {
    return new ProviderError('PROVIDER_TIMEOUT', 'The call was stopped.', true);
  }
  if (error instanceof Anthropic.APIConnectionTimeoutError) {
    return new ProviderError('PROVIDER_TIMEOUT', 'The provider did not answer in time.', true);
  }
  if (error instanceof Anthropic.APIConnectionError) {
    return new ProviderError('PROVIDER_NETWORK', 'The provider could not be reached.', true);
  }
  if (
    error instanceof Anthropic.AuthenticationError ||
    error instanceof Anthropic.PermissionDeniedError
  ) {
    return new ProviderError(
      'PROVIDER_AUTH',
      'The provider rejected the API key or its permissions.',
      false,
    );
  }
  if (error instanceof Anthropic.RateLimitError) {
    return new ProviderError('PROVIDER_RATE_LIMIT', 'The provider rate limit was reached.', true);
  }
  if (error instanceof Anthropic.InternalServerError) {
    return new ProviderError('PROVIDER_OVERLOADED', 'The provider is overloaded or failing.', true);
  }
  if (error instanceof Anthropic.BadRequestError || error instanceof Anthropic.NotFoundError) {
    return new ProviderError(
      'PROVIDER_BAD_REQUEST',
      'The provider rejected the request: ' + error.message,
      false,
    );
  }
  if (error instanceof Anthropic.APIError) {
    const transient = typeof error.status === 'number' && error.status >= 500;
    return new ProviderError(
      'PROVIDER_ERROR',
      `Provider error ${String(error.status)}.`,
      transient,
    );
  }
  return new ProviderError('PROVIDER_ERROR', 'Unexpected provider failure.', false);
}
