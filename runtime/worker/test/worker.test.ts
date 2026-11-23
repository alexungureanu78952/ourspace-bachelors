import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createServer } from 'node:http';
import type { IncomingMessage, Server } from 'node:http';
import { dirname, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { canonicalJson, sha256 } from '../../artifacts/src/assemble.js';
import { dataFixture, sourceFixture } from '../../profile-v1/fixture.js';
import { buildRuntime, buildRuntimeV2 } from '../../profile-v1/runtime.js';
import { ProfilesWorkerClient } from '../src/client.js';
import type { AttemptRequest, AttemptResult, Claim, Completion } from '../src/protocol.js';
import { runSandboxed, sandboxArgs } from '../src/sandbox.js';
import { processClaim } from '../src/worker.js';
import type { WorkerOptions } from '../src/worker.js';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../../../..');
const runtime = await buildRuntime();
const runtimeV2 = await buildRuntimeV2();
const framingOrigin = 'https://app.example.test';
const request = (source: unknown = sourceFixture): AttemptRequest => ({
  source,
  data: dataFixture,
  runtime,
  framingOrigin,
});

void test('sandboxed child cannot write, spawn processes or read outside the build', () => {
  const output = execFileSync(process.execPath, [...sandboxArgs(resolve(here, 'probe.js')), root], {
    env: { SECRET: 'must-not-leak' },
  });
  const result = JSON.parse(output.toString('utf8')) as Record<string, unknown>;
  // runSandboxed additionally starts the child with an empty environment; the permission flags are what is probed here.
  assert.equal(result.readOutside, 'ERR_ACCESS_DENIED');
  assert.equal(result.readBuild, 'allowed');
  assert.equal(result.write, 'ERR_ACCESS_DENIED');
  assert.equal(result.spawn, 'ERR_ACCESS_DENIED');
});

void test('valid source produces an artifact bound to the canonical source digest', async () => {
  const result = await runSandboxed(request());
  assert.equal(result.outcome, 'succeeded');
  assert.ok(result.outcome === 'succeeded');
  assert.equal(result.artifact.metadata.sourceDigest, sha256(canonicalJson(sourceFixture)));
  assert.equal(result.artifact.metadata.htmlDigest, sha256(result.artifact.html));
  assert.match(
    result.artifact.headers['Content-Security-Policy'] ?? '',
    /frame-ancestors https:\/\/app\.example\.test; sandbox allow-scripts$/,
  );
});

void test('unsupported source is rejected with runtime diagnostics', async () => {
  const hostile = {
    ...sourceFixture,
    files: {
      ...sourceFixture.files,
      'Profile.tsx':
        'export default function Profile({ data }) { return <main onClick={fetch("/x")}>{data.bio}</main>; }',
    },
  };
  const result = await runSandboxed(request(hostile));
  assert.equal(result.outcome, 'rejected');
  assert.ok(result.diagnostics.length > 0);
  assert.equal(result.diagnostics[0]?.severity, 'error');
});

void test('time budget is enforced and attributed to resource limits', async () => {
  const result = await runSandboxed(request(), { timeoutMs: 1, heapMb: 128, maxOutputBytes: 1e7 });
  assert.equal(result.outcome, 'failed');
  assert.equal(result.diagnostics[0]?.code, 'BUILD_RESOURCE_LIMIT');
  assert.ok(result.outcome === 'failed' && result.transient !== true);
});

interface FakeProfiles {
  server: Server;
  client: ProfilesWorkerClient;
  completions: Completion[];
  cancel: boolean;
  staleHeartbeat: boolean;
}

async function fakeProfiles(): Promise<FakeProfiles> {
  const state = { completions: [] as Completion[], cancel: false, staleHeartbeat: false };
  const read = async (message: IncomingMessage): Promise<unknown> => {
    const chunks: Buffer[] = [];
    for await (const chunk of message) chunks.push(chunk as Buffer);
    return JSON.parse(Buffer.concat(chunks).toString('utf8'));
  };
  const server = createServer((message, response) => {
    void (async () => {
      const body = await read(message);
      assert.equal(message.headers.authorization, 'Bearer test-token');
      if (message.url?.endsWith('/heartbeat')) {
        response.writeHead(state.staleHeartbeat ? 409 : 200, {
          'Content-Type': 'application/json',
        });
        response.end(
          JSON.stringify({
            leaseExpiresAt: new Date().toISOString(),
            cancellationRequested: state.cancel,
          }),
        );
        return;
      }
      state.completions.push(body as Completion);
      response.writeHead(200, { 'Content-Type': 'application/json' });
      response.end('{}');
    })();
  });
  await new Promise<void>((done) => server.listen(0, '127.0.0.1', done));
  const address = server.address();
  assert.ok(address && typeof address !== 'string');
  const tokens = { token: () => Promise.resolve('test-token'), invalidate: () => undefined };
  const client = new ProfilesWorkerClient('http://127.0.0.1:' + String(address.port), tokens);
  return Object.assign(state, { server, client });
}

const claim: Claim = {
  jobId: '00000000-0000-0000-0000-000000000001',
  attemptId: '00000000-0000-0000-0000-000000000002',
  attemptNumber: 1,
  fencingToken: 7,
  leaseExpiresAt: new Date().toISOString(),
  source: sourceFixture,
  data: dataFixture,
  assetOrigin: 'https://content.example.test',
};

const options = (run?: WorkerOptions['run']): WorkerOptions => ({
  workerId: 'test',
  framingOrigin,
  runtime,
  runtimeV2,
  heartbeatMs: 20,
  idleDelayMs: 10,
  maxIdleDelayMs: 10,
  log: () => undefined,
  ...(run ? { run } : {}),
});

const waitForAbort = (_request: AttemptRequest, signal: AbortSignal): Promise<AttemptResult> =>
  new Promise((done) =>
    signal.addEventListener('abort', () =>
      done({
        outcome: 'failed',
        diagnostics: [
          { code: 'BUILD_CANCELLED', severity: 'error', message: 'stopped', path: '$' },
        ],
      }),
    ),
  );

void test('worker reports one completion carrying the fencing token and artifact', async () => {
  const fake = await fakeProfiles();
  try {
    assert.equal(await processClaim(fake.client, claim, options()), 'completed');
    assert.equal(fake.completions.length, 1);
    const completion = fake.completions[0];
    assert.equal(completion?.fencingToken, 7);
    assert.equal(completion?.outcome, 'succeeded');
    assert.equal(completion?.transient, false);
    assert.ok(completion?.artifact?.html.startsWith('<!doctype html>'));
  } finally {
    fake.server.close();
  }
});

void test('cancellation seen on heartbeat stops the attempt and still reports', async () => {
  const fake = await fakeProfiles();
  fake.cancel = true;
  try {
    assert.equal(await processClaim(fake.client, claim, options(waitForAbort)), 'completed');
    assert.equal(fake.completions[0]?.outcome, 'failed');
  } finally {
    fake.server.close();
  }
});

void test('a lost lease stops the attempt and submits nothing', async () => {
  const fake = await fakeProfiles();
  fake.staleHeartbeat = true;
  try {
    assert.equal(await processClaim(fake.client, claim, options(waitForAbort)), 'lost');
    assert.equal(fake.completions.length, 0);
  } finally {
    fake.server.close();
  }
});
