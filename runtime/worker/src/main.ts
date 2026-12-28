// Worker process. WORKER_MODE selects the job type:
//   build       validation/artifact builds (default; needs no internet access)
//   generation  AI generation steps (needs the LLM provider's network access, never parses source itself)
//   moderation  AI content-safety reviews of consented published drafts
//   assets      bounded avatar decoding/re-encoding (separate process, no provider access)
//   media       bounded post image/audio/video normalization through the Content service (no provider access)
// Keeping them in separate processes lets the build worker stay on an internal-only network.
// Configuration comes from the environment; secrets are read from files so they never appear in process listings.
import { readFileSync } from 'node:fs';
import { hostname } from 'node:os';
import { buildRuntime, buildRuntimeV2 } from '../../profile-v1/runtime.js';
import { runAvatarWorker } from './assets/run.js';
import { ClientCredentialsTokenSource, ProfilesWorkerClient } from './client.js';
import { runGenerationWorker } from './generation/loop.js';
import { generationTarget, providerFromEnvironment } from './llm/config.js';
import { runMediaWorker } from './media/run.js';
import { runModerationWorker } from './moderation/run.js';
import { runWorker } from './worker.js';

function required(name: string): string {
  const value = process.env[name];
  if (!value) throw new Error(`${name} must be configured.`);
  return value;
}

function exactOrigin(name: string): string {
  const value = required(name);
  const url = new URL(value);
  if (url.protocol !== 'https:' || url.origin !== value) {
    throw new Error(`${name} must be an exact HTTPS origin.`);
  }
  return value;
}

const mode = process.env.WORKER_MODE ?? 'build';
if (
  mode !== 'build' &&
  mode !== 'generation' &&
  mode !== 'moderation' &&
  mode !== 'assets' &&
  mode !== 'media'
)
  throw new Error('WORKER_MODE must be build, generation, moderation, assets or media.');

const tokens = new ClientCredentialsTokenSource({
  tokenEndpoint: exactOrigin('WORKER_IDENTITY_ORIGIN') + '/connect/token',
  clientId: process.env.WORKER_CLIENT_ID ?? 'ourspace-worker',
  clientSecret: readFileSync(required('WORKER_CLIENT_SECRET_FILE'), 'utf8').trim(),
  scope: mode === 'media' ? 'ourspace.content-worker' : 'ourspace.worker',
});
const shutdown = new AbortController();
process.once('SIGTERM', () => shutdown.abort());
process.once('SIGINT', () => shutdown.abort());
const log = (message: string): void => console.log(new Date().toISOString() + ' ' + message);
const workerId = process.env.WORKER_ID ?? hostname();

if (mode === 'media') {
  const content = new ProfilesWorkerClient(exactOrigin('WORKER_CONTENT_ORIGIN'), tokens);
  log('media worker started');
  await runMediaWorker(
    content,
    { heartbeatMs: 30_000, idleDelayMs: 1_000, maxIdleDelayMs: 5_000, log },
    shutdown.signal,
  );
} else {
  const client = new ProfilesWorkerClient(exactOrigin('WORKER_PROFILES_ORIGIN'), tokens);
  if (mode === 'assets') {
    log('avatar worker started');
    await runAvatarWorker(
      client,
      { heartbeatMs: 30_000, idleDelayMs: 1_000, maxIdleDelayMs: 5_000, log },
      shutdown.signal,
    );
  } else if (mode === 'moderation') {
    const provider = providerFromEnvironment();
    if (!provider) {
      log('moderation disabled: set LLM_PROVIDER to enable it');
      const keepAlive = setInterval(() => undefined, 60_000);
      await new Promise<void>((resolve) =>
        shutdown.signal.addEventListener('abort', () => {
          clearInterval(keepAlive);
          resolve();
        }),
      );
    } else {
      log(`moderation worker started; provider ${provider.name}, model ${provider.model}`);
      await runModerationWorker(
        client,
        provider,
        { heartbeatMs: 30_000, idleDelayMs: 1_000, maxIdleDelayMs: 5_000, log },
        shutdown.signal,
      );
    }
  } else if (mode === 'generation') {
    const provider = providerFromEnvironment();
    if (!provider) {
      // Nothing to do without a provider; idle instead of crash-looping so the deployment stays healthy.
      log('generation disabled: set LLM_PROVIDER to enable it');
      // A pending promise alone does not keep Node alive (it would exit with code 13); a timer does.
      const keepAlive = setInterval(() => undefined, 60_000);
      await new Promise<void>((resolve) =>
        shutdown.signal.addEventListener('abort', () => {
          clearInterval(keepAlive);
          resolve();
        }),
      );
    } else {
      const target = generationTarget();
      log(
        `generation worker started; provider ${provider.name}, model ${provider.model}, target ${target}`,
      );
      await runGenerationWorker(
        client,
        provider,
        { workerId, target, heartbeatMs: 30_000, idleDelayMs: 1_000, maxIdleDelayMs: 5_000, log },
        shutdown.signal,
      );
    }
  } else {
    const [runtime, runtimeV2] = await Promise.all([buildRuntime(), buildRuntimeV2()]);
    log(
      `build worker started; runtimes ${runtime.runtimeVersion} ${runtime.sha256}, ${runtimeV2.runtimeVersion} ${runtimeV2.sha256}`,
    );
    await runWorker(
      client,
      {
        workerId,
        framingOrigin: exactOrigin('WORKER_FRAMING_ORIGIN'),
        runtime,
        runtimeV2,
        heartbeatMs: 20_000,
        idleDelayMs: 500,
        maxIdleDelayMs: 5_000,
        log,
      },
      shutdown.signal,
    );
  }
}
log('worker stopped');
