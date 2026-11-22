import type { ProviderError } from './provider.js';
import type { ModelProvider, StructuredRequest, StructuredResult } from './provider.js';

/** One scripted reply: a JSON value, an unusable reply, or a provider failure. */
export type ScriptedReply =
  { json: unknown } | { unusable: 'truncated' | 'malformed' | 'empty' } | { error: ProviderError };

/**
 * Deterministic provider for tests and offline demos: returns its replies in order and records every request.
 * Each reply reports fixed token usage so budget logic can be exercised.
 */
export class ScriptedProvider implements ModelProvider {
  readonly name = 'scripted';
  readonly requests: StructuredRequest[] = [];
  private next = 0;

  constructor(
    private readonly replies: readonly ScriptedReply[],
    readonly model = 'scripted-model',
    private readonly tokensPerCall = { inputTokens: 1000, outputTokens: 400 },
  ) {}

  generateObject(request: StructuredRequest): Promise<StructuredResult> {
    this.requests.push(request);
    const reply = this.replies[Math.min(this.next++, this.replies.length - 1)];
    if (!reply) return Promise.reject(new Error('ScriptedProvider has no replies.'));
    if ('error' in reply) return Promise.reject(reply.error);
    const base = { usage: this.tokensPerCall, model: this.model, latencyMs: 1 };
    return Promise.resolve(
      'json' in reply
        ? { kind: 'json', value: reply.json, ...base }
        : { kind: 'unusable', reason: reply.unusable, ...base },
    );
  }
}
