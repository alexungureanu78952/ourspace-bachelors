import { StaleLeaseError } from '../client.js';
import type { ProfilesWorkerClient } from '../client.js';
import type { MediaClaim, MediaCompletion } from '../protocol.js';
import { processMedia } from './process.js';

async function processClaim(claim: MediaClaim): Promise<MediaCompletion> {
  try {
    const variants = await processMedia(
      claim.kind,
      claim.declaredContentType,
      Buffer.from(claim.originalBase64, 'base64'),
    );
    return {
      fencingToken: claim.fencingToken,
      succeeded: true,
      variants: variants.map((variant) => ({
        name: variant.name,
        contentType: variant.contentType,
        base64: variant.bytes.toString('base64'),
        ...(variant.width === undefined ? {} : { width: variant.width }),
        ...(variant.height === undefined ? {} : { height: variant.height }),
        ...(variant.durationMs === undefined ? {} : { durationMs: variant.durationMs }),
      })),
    };
  } catch (error) {
    return {
      fencingToken: claim.fencingToken,
      succeeded: false,
      reason:
        error instanceof Error ? error.message.slice(0, 1000) : 'The media could not be processed.',
    };
  }
}

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));

export async function runMediaWorker(
  client: ProfilesWorkerClient,
  options: {
    heartbeatMs: number;
    idleDelayMs: number;
    maxIdleDelayMs: number;
    log: (message: string) => void;
  },
  signal: AbortSignal,
): Promise<void> {
  let idle = options.idleDelayMs;
  while (!signal.aborted) {
    try {
      const claim = await client.claimMedia();
      if (!claim) {
        await sleep(idle);
        idle = Math.min(idle * 2, options.maxIdleDelayMs);
        continue;
      }
      idle = options.idleDelayMs;
      let lost = false;
      const heartbeat = setInterval(() => {
        client.heartbeatMedia(claim.jobId, claim.fencingToken).catch((error: unknown) => {
          if (error instanceof StaleLeaseError) lost = true;
        });
      }, options.heartbeatMs);
      let result: MediaCompletion;
      try {
        result = await processClaim(claim);
      } finally {
        clearInterval(heartbeat);
      }
      if (lost) continue;
      try {
        await client.completeMedia(claim.jobId, result);
      } catch (error) {
        options.log(
          'media ' +
            claim.jobId +
            ' report failed: ' +
            (error instanceof Error ? error.message : String(error)),
        );
      }
      options.log('media ' + claim.jobId + ': ' + (result.succeeded ? 'completed' : 'failed'));
    } catch (error) {
      options.log(
        'media worker error: ' + (error instanceof Error ? error.message : String(error)),
      );
      await sleep(options.maxIdleDelayMs);
    }
  }
}
