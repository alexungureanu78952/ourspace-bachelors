import { createHash } from 'node:crypto';
import sharp from 'sharp';
import { StaleLeaseError } from '../client.js';
import type { ProfilesWorkerClient } from '../client.js';
import type { AvatarClaim, AvatarCompletion } from '../protocol.js';

const MAX_INPUT_BYTES = 5 * 1024 * 1024;
const MAX_OUTPUT_BYTES = 2 * 1024 * 1024;
const MAX_INPUT_PIXELS = 16_000_000;
const AVATAR_SIZE = 512;

export interface ProcessedAvatar {
  bytes: Buffer;
  width: number;
  height: number;
  sha256: string;
}

export async function processAvatar(input: Buffer): Promise<ProcessedAvatar> {
  if (input.length === 0 || input.length > MAX_INPUT_BYTES)
    throw new Error('The uploaded image is empty or too large.');
  const image = sharp(input, {
    limitInputPixels: MAX_INPUT_PIXELS,
    failOn: 'error',
    animated: false,
  });
  const metadata = await image.metadata();
  if (!metadata.format || !['jpeg', 'png', 'webp'].includes(metadata.format))
    throw new Error('Only JPEG, PNG and WebP images are supported.');
  if ((metadata.pages ?? 1) > 1) throw new Error('Animated images are not supported.');

  // rotate() applies EXIF orientation; the WebP encoder writes no metadata.
  const bytes = await image
    .rotate()
    .resize(AVATAR_SIZE, AVATAR_SIZE, { fit: 'cover', position: 'attention' })
    .webp({ quality: 82, effort: 4 })
    .toBuffer();
  if (bytes.length === 0 || bytes.length > MAX_OUTPUT_BYTES)
    throw new Error('The processed image exceeds the size limit.');
  const processed = await sharp(bytes).metadata();
  if (processed.width !== AVATAR_SIZE || processed.height !== AVATAR_SIZE)
    throw new Error('The processed image has unexpected dimensions.');
  return {
    bytes,
    width: processed.width,
    height: processed.height,
    sha256: createHash('sha256').update(bytes).digest('hex'),
  };
}

async function processClaim(claim: AvatarClaim): Promise<AvatarCompletion> {
  try {
    const processed = await processAvatar(Buffer.from(claim.originalBase64, 'base64'));
    return {
      fencingToken: claim.fencingToken,
      succeeded: true,
      webpBase64: processed.bytes.toString('base64'),
      width: processed.width,
      height: processed.height,
      sha256: processed.sha256,
    };
  } catch (error) {
    return {
      fencingToken: claim.fencingToken,
      succeeded: false,
      reason:
        error instanceof Error ? error.message.slice(0, 1000) : 'The image could not be processed.',
    };
  }
}

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));

export async function runAvatarWorker(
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
      const claim = await client.claimAvatar();
      if (!claim) {
        await sleep(idle);
        idle = Math.min(idle * 2, options.maxIdleDelayMs);
        continue;
      }
      idle = options.idleDelayMs;
      let lost = false;
      const heartbeat = setInterval(() => {
        client.heartbeatAvatar(claim.jobId, claim.fencingToken).catch((error: unknown) => {
          if (error instanceof StaleLeaseError) {
            lost = true;
          }
        });
      }, options.heartbeatMs);

      let result: AvatarCompletion;
      try {
        result = await processClaim(claim);
      } finally {
        clearInterval(heartbeat);
      }
      if (lost) continue;
      try {
        await client.completeAvatar(claim.jobId, result);
      } catch (error) {
        options.log(
          'avatar ' +
            claim.jobId +
            ' report failed: ' +
            (error instanceof Error ? error.message : String(error)),
        );
      }
      options.log('avatar ' + claim.jobId + ': ' + (result.succeeded ? 'completed' : 'failed'));
    } catch (error) {
      options.log(
        'avatar worker error: ' + (error instanceof Error ? error.message : String(error)),
      );
      await sleep(options.maxIdleDelayMs);
    }
  }
}
