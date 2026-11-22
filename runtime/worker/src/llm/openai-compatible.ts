import { ProviderError, parseJsonReply } from './provider.js';
import type { ModelProvider, StructuredRequest, StructuredResult } from './provider.js';

export interface OpenAiCompatibleOptions {
  /** Base URL including the API version path, e.g. https://api.openai.com/v1 or http://localhost:11434/v1. */
  baseUrl: string;
  /** Omitted for local servers that need no key. */
  apiKey?: string;
  model: string;
  timeoutMs: number;
  /**
   * How JSON is requested: json_schema (strict schema), json_object (any JSON object) or none (prompt only).
   * Use the strongest mode the server supports.
   */
  structuredOutput: 'json_schema' | 'json_object' | 'none';
  /** Name of the reply-length field; newer OpenAI models expect max_completion_tokens. */
  maxTokensParam: 'max_tokens' | 'max_completion_tokens';
  /** strict schemas require every property; set false for schemas with optional fields. Default true. */
  jsonStrict?: boolean;
  fetcher?: typeof fetch;
}

interface ChatCompletion {
  model?: string;
  choices?: {
    finish_reason?: string;
    message?: { content?: string | null; refusal?: string | null };
  }[];
  usage?: { prompt_tokens?: number; completion_tokens?: number };
}

/**
 * Chat Completions wire format, spoken by OpenAI and many other providers and local servers
 * (OpenRouter, Mistral, Groq, Ollama, vLLM, LM Studio).
 */
export class OpenAiCompatibleProvider implements ModelProvider {
  readonly name = 'openai-compatible';
  readonly model: string;

  constructor(private readonly options: OpenAiCompatibleOptions) {
    this.model = options.model;
  }

  async generateObject(request: StructuredRequest): Promise<StructuredResult> {
    const started = Date.now();
    const format =
      this.options.structuredOutput === 'json_schema'
        ? {
            response_format: {
              type: 'json_schema',
              json_schema: {
                name: request.output.name,
                schema: request.output.schema,
                strict: this.options.jsonStrict ?? true,
              },
            },
          }
        : this.options.structuredOutput === 'json_object'
          ? { response_format: { type: 'json_object' } }
          : {};
    let response: Response;
    try {
      response = await (this.options.fetcher ?? fetch)(
        this.options.baseUrl.replace(/\/+$/, '') + '/chat/completions',
        {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            ...(this.options.apiKey ? { Authorization: 'Bearer ' + this.options.apiKey } : {}),
            ...(request.sessionId ? { 'x-opencode-session': request.sessionId } : {}),
          },
          body: JSON.stringify({
            model: this.model,
            messages: [
              { role: 'system', content: request.system },
              { role: 'user', content: request.user },
            ],
            [this.options.maxTokensParam]: request.maxOutputTokens,
            ...format,
          }),
          signal: AbortSignal.any([request.signal, AbortSignal.timeout(this.options.timeoutMs)]),
        },
      );
    } catch (error) {
      const timeout =
        error instanceof DOMException &&
        (error.name === 'TimeoutError' || error.name === 'AbortError');
      throw timeout
        ? new ProviderError('PROVIDER_TIMEOUT', 'The provider did not answer in time.', true)
        : new ProviderError('PROVIDER_NETWORK', 'The provider could not be reached.', true);
    }
    if (!response.ok) {
      await response.body?.cancel();
      throw statusError(response.status);
    }

    const body = (await response.json().catch(() => ({}))) as ChatCompletion;
    const latencyMs = Date.now() - started;
    const usage = {
      inputTokens: body.usage?.prompt_tokens ?? 0,
      outputTokens: body.usage?.completion_tokens ?? 0,
    };
    const base = { usage, model: body.model ?? this.model, latencyMs };
    const choice = body.choices?.[0];
    if (choice?.message?.refusal || choice?.finish_reason === 'content_filter') {
      throw new ProviderError('PROVIDER_REFUSAL', 'The model declined this request.', false, usage);
    }
    if (choice?.finish_reason === 'length')
      return { kind: 'unusable', reason: 'truncated', ...base };
    const text = choice?.message?.content ?? '';
    if (text.trim().length === 0) return { kind: 'unusable', reason: 'empty', ...base };
    const parsed = parseJsonReply(text);
    return parsed.ok
      ? { kind: 'json', value: parsed.value, ...base }
      : { kind: 'unusable', reason: 'malformed', ...base };
  }
}

function statusError(status: number): ProviderError {
  if (status === 401 || status === 403) {
    return new ProviderError(
      'PROVIDER_AUTH',
      'The provider rejected the API key or its permissions.',
      false,
    );
  }
  if (status === 429)
    return new ProviderError('PROVIDER_RATE_LIMIT', 'The provider rate limit was reached.', true);
  if (status === 408 || status === 409 || status >= 500) {
    return new ProviderError(
      'PROVIDER_OVERLOADED',
      `The provider is unavailable (HTTP ${String(status)}).`,
      true,
    );
  }
  return new ProviderError(
    'PROVIDER_BAD_REQUEST',
    `The provider rejected the request (HTTP ${String(status)}).`,
    false,
  );
}
