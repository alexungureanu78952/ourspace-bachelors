import { VERSIONS } from '../../contracts/src/policy.js';
import type { RuntimeDescriptor, RuntimeDescriptorV2 } from '../../contracts/src/schemas.js';
import { StaleLeaseError } from './client.js';
import type { ProfilesWorkerClient } from './client.js';
import type { AttemptRequest, AttemptResult, Claim } from './protocol.js';
import { runSandboxed } from './sandbox.js';

export interface WorkerOptions {
  workerId: string;
  framingOrigin: string;
  runtime: RuntimeDescriptor;
  runtimeV2: RuntimeDescriptorV2;
  heartbeatMs: number;
  idleDelayMs: number;
  maxIdleDelayMs: number;
  log: (message: string) => void;
  run?: (request: AttemptRequest, signal: AbortSignal) => Promise<AttemptResult>;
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

/** Processes one claimed job: run the attempt while heartbeating, then report exactly one result. */
export async function processClaim(
  client: ProfilesWorkerClient,
  claim: Claim,
  options: WorkerOptions,
): Promise<'completed' | 'lost'> {
  const attempt = new AbortController();
  let lost = false;
  const heartbeat = setInterval(() => {
    client.heartbeat(claim.jobId, claim.fencingToken).then(
      (lease) => {
        if (lease.cancellationRequested) attempt.abort();
      },
      (error: unknown) => {
        if (error instanceof StaleLeaseError) {
          lost = true;
          attempt.abort();
        }
        // Other heartbeat errors are tolerated until the lease itself expires.
      },
    );
  }, options.heartbeatMs);

  const version = (claim.source as { manifest?: { schemaVersion?: unknown } } | null)?.manifest
    ?.schemaVersion;
  const runtime = version === VERSIONS.sourceV2 ? options.runtimeV2 : options.runtime;
  let result: AttemptResult;
  try {
    const run = options.run ?? ((request, signal) => runSandboxed(request, undefined, signal));
    result = await run(
      {
        source: claim.source,
        data: claim.data,
        runtime,
        framingOrigin: options.framingOrigin,
        assetOrigin: claim.assetOrigin,
      },
      attempt.signal,
    );
  } finally {
    clearInterval(heartbeat);
  }
  if (lost) return 'lost';

  const completion = {
    fencingToken: claim.fencingToken,
    outcome: result.outcome,
    transient: result.outcome === 'failed' && result.transient === true,
    diagnostics: result.diagnostics,
    ...(result.outcome === 'succeeded' ? { artifact: result.artifact } : {}),
  };
  for (let attempt = 1; ; attempt++) {
    try {
      // Completion is idempotent on the server, so network failures are retried with the same payload.
      await client.complete(claim.jobId, completion);
      return 'completed';
    } catch (error) {
      if (error instanceof StaleLeaseError) return 'lost';
      if (attempt >= 3) throw error;
      await new Promise((resolve) => setTimeout(resolve, 500 * attempt));
    }
  }
}

/** Claims and processes jobs one at a time until the signal aborts. */
export async function runWorker(
  client: ProfilesWorkerClient,
  options: WorkerOptions,
  signal: AbortSignal,
): Promise<void> {
  let idle = options.idleDelayMs;
  while (!signal.aborted) {
    try {
      const claim = await client.claim(options.workerId);
      if (!claim) {
        await sleep(idle, signal);
        idle = Math.min(idle * 2, options.maxIdleDelayMs);
        continue;
      }
      idle = options.idleDelayMs;
      const outcome = await processClaim(client, claim, options);
      options.log(`job ${claim.jobId} attempt ${String(claim.attemptNumber)}: ${outcome}`);
    } catch (error) {
      options.log('worker error: ' + (error instanceof Error ? error.message : String(error)));
      await sleep(options.maxIdleDelayMs, signal);
    }
  }
}
