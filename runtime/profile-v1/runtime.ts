import { build } from 'esbuild';
import { fileURLToPath } from 'node:url';
import { VERSIONS } from '../contracts/src/policy.js';
import type { RuntimeDescriptor, RuntimeDescriptorV2 } from '../contracts/src/schemas.js';
import { sha256 } from '../artifacts/src/assemble.js';
async function bundleRuntime(): Promise<string> {
  const result = await build({
    entryPoints: [fileURLToPath(new URL('../renderer/src/browser.js', import.meta.url))],
    bundle: true,
    write: false,
    minify: true,
    platform: 'browser',
    format: 'iife',
    define: { 'process.env.NODE_ENV': '"production"' },
  });
  const code = result.outputFiles[0]?.text;
  if (!code) throw new Error('Runtime build produced no output');
  return code;
}
export async function buildRuntime(): Promise<RuntimeDescriptor> {
  const code = await bundleRuntime();
  return {
    runtimeVersion: VERSIONS.runtime,
    treeSchemaVersion: VERSIONS.tree,
    policyVersion: VERSIONS.policy,
    code,
    sha256: sha256(code),
  };
}
/** The same renderer bundle, described with the version-2 contract identifiers. */
export async function buildRuntimeV2(): Promise<RuntimeDescriptorV2> {
  const code = await bundleRuntime();
  return {
    runtimeVersion: VERSIONS.runtimeV2,
    treeSchemaVersion: VERSIONS.treeV2,
    policyVersion: VERSIONS.policyV2,
    code,
    sha256: sha256(code),
  };
}
