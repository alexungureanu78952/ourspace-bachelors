import { StaleLeaseError } from '../client.js';
import type { ProfilesWorkerClient } from '../client.js';
import type { GenerationTarget } from '../llm/config.js';
import type { ModelProvider } from '../llm/provider.js';
import type { GenerationClaim } from '../protocol.js';
import { generateStep } from './generate.js';

export interface GenerationLoopOptions {
  workerId: string;
  target: GenerationTarget;
  heartbeatMs: number;
  idleDelayMs: number;
  maxIdleDelayMs: number;
  log: (message: string) => void;
}

/** Runs one model call while heartbeating the run lease, then reports it exactly once. */
export async function processGenerationClaim(
  client: ProfilesWorkerClient,
  provider: ModelProvider,
  claim: GenerationClaim,
  options: Pick<GenerationLoopOptions, 'heartbeatMs' | 'target'>,
): Promise<'reported' | 'lost'> {
  const call = new AbortController();
  let lost = false;
  const heartbeat = setInterval(() => {
    client.heartbeatGeneration(claim.runId, claim.fencingToken).then(
      (lease) => {
        if (lease.cancellationRequested) call.abort();
      },
      (error: unknown) => {
        if (error instanceof StaleLeaseError) {
          lost = true;
          call.abort();
        }
      },
    );
  }, options.heartbeatMs);

  let report;
  try {
    report = await generateStep(provider, claim, call.signal, options.target);
  } finally {
    clearInterval(heartbeat);
  }
  if (lost) return 'lost';

  for (let attempt = 1; ; attempt++) {
    try {
      // Reports are idempotent on the server, so a network failure is retried with the same payload.
      await client.reportGeneration(claim.runId, report);
      return 'reported';
    } catch (error) {
      if (error instanceof StaleLeaseError) return 'lost';
      if (attempt >= 3) throw error;
      await new Promise((resolve) => setTimeout(resolve, 500 * attempt));
    }
  }
}

/** Claims and processes generation steps one at a time until the signal aborts. Prompts are never logged. */
export async function runGenerationWorker(
  client: ProfilesWorkerClient,
  provider: ModelProvider,
  options: GenerationLoopOptions,
  signal: AbortSignal,
): Promise<void> {
  let idle = options.idleDelayMs;
  while (!signal.aborted) {
    try {
      const claim = await client.claimGeneration(options.workerId);
      if (!claim) {
        await sleep(idle, signal);
        idle = Math.min(idle * 2, options.maxIdleDelayMs);
        continue;
      }
      idle = options.idleDelayMs;
      const outcome = await processGenerationClaim(client, provider, claim, options);
      options.log(
        `generation ${claim.runId} step ${String(claim.stepNumber)} (${claim.kind}): ${outcome}`,
      );
    } catch (error) {
      options.log(
        'generation worker error: ' + (error instanceof Error ? error.message : String(error)),
      );
      await sleep(options.maxIdleDelayMs, signal);
    }
  }
}

const sleep = (ms: number, signal: AbortSignal): Promise<void> =>
  new Promise((resolve) => {
    const timer = setTimeout(resolve, ms);
    signal.addEventListener(
      'abort',
      () => {
        clearTimeout(timer);
        resolve();
      },
      { once: true },
    );
  });
