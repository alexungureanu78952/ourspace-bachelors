// Provider-neutral model interface. Generation code depends only on this module; each adapter maps one
// provider's API (structured-output mechanism, usage fields, error classes) onto it.

/** JSON Schema for a single JSON object reply. Adapters pass it to the provider's structured-output feature. */
export interface ObjectSchema {
  name: string;
  schema: Readonly<Record<string, unknown>>;
}

export interface StructuredRequest {
  system: string;
  user: string;
  output: ObjectSchema;
  /** Upper bound for the reply, including any reasoning the provider bills as output. */
  maxOutputTokens: number;
  /** Stable id for prompt caching and routing, where the provider uses one (OpenCode Go). */
  sessionId?: string;
  signal: AbortSignal;
}

export interface Usage {
  inputTokens: number;
  outputTokens: number;
}

export type StructuredResult =
  /** The reply parsed as JSON. Its shape is not yet validated against the schema. */
  | { kind: 'json'; value: unknown; usage: Usage; model: string; latencyMs: number }
  /** The provider answered, but the reply is unusable (truncated, empty or not JSON). */
  | {
      kind: 'unusable';
      reason: 'truncated' | 'malformed' | 'empty';
      usage: Usage;
      model: string;
      latencyMs: number;
    };

export type ProviderErrorCode =
  | 'PROVIDER_AUTH'
  | 'PROVIDER_RATE_LIMIT'
  | 'PROVIDER_OVERLOADED'
  | 'PROVIDER_TIMEOUT'
  | 'PROVIDER_NETWORK'
  | 'PROVIDER_BAD_REQUEST'
  | 'PROVIDER_REFUSAL'
  | 'PROVIDER_ERROR';

/** A failed provider call. Transient errors may be retried later; the others end the run. */
export class ProviderError extends Error {
  constructor(
    readonly code: ProviderErrorCode,
    message: string,
    readonly transient: boolean,
    readonly usage: Usage = { inputTokens: 0, outputTokens: 0 },
  ) {
    super(message);
    this.name = 'ProviderError';
  }
}

export interface ModelProvider {
  /** Stable label recorded with every step, e.g. "anthropic" or "openai-compatible". */
  readonly name: string;
  /** Configured model identifier, recorded with every step. */
  readonly model: string;
  generateObject(request: StructuredRequest): Promise<StructuredResult>;
}

/** Parses a reply that should be one JSON object, tolerating a surrounding Markdown code fence. */
export function parseJsonReply(text: string): { ok: true; value: unknown } | { ok: false } {
  const trimmed = text.trim();
  if (trimmed.length === 0) return { ok: false };
  const fenced = /^```(?:json)?\s*\n([\s\S]*?)\n?```$/i.exec(trimmed);
  try {
    return { ok: true, value: JSON.parse(fenced?.[1] ?? trimmed) as unknown };
  } catch {
    return { ok: false };
  }
}
