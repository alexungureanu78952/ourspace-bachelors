import { spawn } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { AttemptRequest, AttemptResult, WorkerDiagnostic } from './protocol.js';

export interface SandboxLimits {
  /** Wall-clock limit; the child is killed with SIGKILL when exceeded. */
  timeoutMs: number;
  /** V8 old-space heap limit for the child. */
  heapMb: number;
  /** Maximum stdout bytes accepted from the child. */
  maxOutputBytes: number;
}

export const DEFAULT_LIMITS: SandboxLimits = {
  timeoutMs: 10_000,
  heapMb: 128,
  maxOutputBytes: 4 * 1024 * 1024,
};

const here = dirname(fileURLToPath(import.meta.url));
const childScript = resolve(here, 'child.js');
// The compiled tree, its dependencies and the module-type manifest are the only readable paths; notably not .local/.
const appRoot = resolve(here, '../../../..');

const limitExceeded = (message: string): WorkerDiagnostic => ({
  code: 'BUILD_RESOURCE_LIMIT',
  severity: 'error',
  message,
  path: '$',
  recommendation: 'Simplify the profile source; it exceeded the validation time or memory budget.',
});

const infrastructure = (message: string): AttemptResult => ({
  outcome: 'failed',
  transient: true,
  diagnostics: [{ code: 'BUILD_INFRASTRUCTURE', severity: 'error', message, path: '$' }],
});

/**
 * Runs one attempt in a fresh Node process: empty environment (no credentials), permission model enabled
 * (filesystem writes, child processes, worker threads and native addons are denied; reads limited to the app),
 * bounded heap, bounded output and a hard timeout. This bounds resource use for a parser that never executes
 * submitted code; it is not an adversarial sandbox for arbitrary code (ADR-004 still governs that path).
 */
/** Node arguments for a sandboxed child running <script>; exported so tests can probe the same restrictions. */
export function sandboxArgs(script: string, limits: SandboxLimits = DEFAULT_LIMITS): string[] {
  return [
    '--permission',
    `--allow-fs-read=${resolve(appRoot, '.build')}`,
    `--allow-fs-read=${resolve(appRoot, 'node_modules')}`,
    `--allow-fs-read=${resolve(appRoot, 'package.json')}`,
    `--max-old-space-size=${String(limits.heapMb)}`,
    '--disallow-code-generation-from-strings',
    script,
  ];
}

export function runSandboxed(
  request: AttemptRequest,
  limits: SandboxLimits = DEFAULT_LIMITS,
  signal?: AbortSignal,
): Promise<AttemptResult> {
  return new Promise((resolvePromise) => {
    const child = spawn(process.execPath, sandboxArgs(childScript, limits), {
      env: {},
      stdio: ['pipe', 'pipe', 'ignore'],
      windowsHide: true,
    });
    const output: Buffer[] = [];
    let outputBytes = 0;
    let settled = false;
    const finish = (result: AttemptResult): void => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      signal?.removeEventListener('abort', onAbort);
      if (child.exitCode === null && child.signalCode === null) child.kill('SIGKILL');
      resolvePromise(result);
    };
    const timer = setTimeout(
      () =>
        finish({
          outcome: 'failed',
          diagnostics: [limitExceeded('Validation exceeded its time budget.')],
        }),
      limits.timeoutMs,
    );
    const onAbort = (): void =>
      finish({
        outcome: 'failed',
        diagnostics: [
          {
            code: 'BUILD_CANCELLED',
            severity: 'error',
            message: 'The attempt was stopped.',
            path: '$',
          },
        ],
      });
    if (signal?.aborted) onAbort();
    signal?.addEventListener('abort', onAbort);

    child.on('error', (error) =>
      finish(infrastructure('Could not start validation: ' + error.message)),
    );
    child.stdout.on('data', (chunk: Buffer) => {
      outputBytes += chunk.length;
      if (outputBytes > limits.maxOutputBytes) {
        finish({
          outcome: 'failed',
          diagnostics: [limitExceeded('Validation output exceeded its size budget.')],
        });
        return;
      }
      output.push(chunk);
    });
    child.on('close', (code) => {
      if (code !== 0) {
        // Heap exhaustion and crashes are attributed to the input's resource use, not retried.
        finish({
          outcome: 'failed',
          diagnostics: [limitExceeded('Validation stopped before completing.')],
        });
        return;
      }
      try {
        finish(JSON.parse(Buffer.concat(output).toString('utf8')) as AttemptResult);
      } catch {
        finish(infrastructure('Validation produced unreadable output.'));
      }
    });
    child.stdin.on('error', () => undefined);
    child.stdin.end(JSON.stringify(request));
  });
}
