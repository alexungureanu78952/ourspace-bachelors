// Runs under the sandbox's exact Node flags (see sandbox.test.ts) and reports which privileged operations succeed.
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const root = process.argv[2] ?? '';
const tryIt = (operation: () => unknown): string => {
  try {
    operation();
    return 'allowed';
  } catch (error) {
    return (error as { code?: string }).code ?? 'error';
  }
};
process.stdout.write(
  JSON.stringify({
    env: Object.keys(process.env).length,
    readOutside: tryIt(() => readFileSync(resolve(root, 'tsconfig.json'))),
    readBuild: tryIt(() => readFileSync(resolve(root, '.build/runtime/worker/test/probe.js'))),
    write: tryIt(() => writeFileSync(resolve(root, '.build/probe-write.txt'), 'x')),
    spawn: tryIt(() => execFileSync(process.execPath, ['--version'])),
  }),
);
