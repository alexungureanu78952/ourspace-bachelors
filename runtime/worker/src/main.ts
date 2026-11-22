// Build worker process. Configuration comes from the environment; the client secret is read from a file so it
// never appears in process listings or container environment dumps.
import { readFileSync } from 'node:fs';
import { hostname } from 'node:os';
import { buildRuntime } from '../../profile-v1/runtime.js';
import { ClientCredentialsTokenSource, ProfilesWorkerClient } from './client.js';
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

const tokens = new ClientCredentialsTokenSource({
  tokenEndpoint: exactOrigin('WORKER_IDENTITY_ORIGIN') + '/connect/token',
  clientId: process.env.WORKER_CLIENT_ID ?? 'ourspace-worker',
  clientSecret: readFileSync(required('WORKER_CLIENT_SECRET_FILE'), 'utf8').trim(),
  scope: 'ourspace.worker',
});
const client = new ProfilesWorkerClient(exactOrigin('WORKER_PROFILES_ORIGIN'), tokens);
const shutdown = new AbortController();
process.once('SIGTERM', () => shutdown.abort());
process.once('SIGINT', () => shutdown.abort());

const runtime = await buildRuntime();
const log = (message: string): void => console.log(new Date().toISOString() + ' ' + message);
log(`worker started; runtime ${runtime.runtimeVersion} ${runtime.sha256}`);
await runWorker(
  client,
  {
    workerId: process.env.WORKER_ID ?? hostname(),
    framingOrigin: exactOrigin('WORKER_FRAMING_ORIGIN'),
    runtime,
    heartbeatMs: 20_000,
    idleDelayMs: 500,
    maxIdleDelayMs: 5_000,
    log,
  },
  shutdown.signal,
);
log('worker stopped');
