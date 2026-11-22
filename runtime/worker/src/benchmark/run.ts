// Generation benchmark: runs fixed scenarios through the production prompt, provider adapter, sandboxed validator
// and repair loop, without the services. Usage (spends provider credits):
//   npm run benchmark -- --yes [--scenarios a,b] [--max-calls 3] [--out .local/benchmarks]
// The provider comes from the same LLM_* environment variables as the generator service.
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { VERSIONS } from '../../../contracts/src/policy.js';
import { buildRuntime } from '../../../profile-v1/runtime.js';
import { generateStep } from '../generation/generate.js';
import { PROMPT_VERSION } from '../generation/prompt.js';
import { providerFromEnvironment } from '../llm/config.js';
import type { ModelProvider } from '../llm/provider.js';
import type { GenerationClaim, WorkerDiagnostic } from '../protocol.js';
import { runSandboxed } from '../sandbox.js';
import type { RuntimeDescriptor } from '../../../contracts/src/schemas.js';

interface Scenario {
  id: string;
  prompt: string;
}

interface ScenarioFile {
  version: string;
  profile: { displayName: string; bio: string };
  scenarios: Scenario[];
}

export interface StepRecord {
  kind: 'generate' | 'repair';
  outcome: string;
  build?: string;
  diagnostics: string[];
  inputTokens: number;
  outputTokens: number;
  latencyMs: number;
}

export interface ScenarioResult {
  id: string;
  status: 'succeeded' | 'exhausted' | 'failed';
  validFirstTry: boolean;
  modelCalls: number;
  inputTokens: number;
  outputTokens: number;
  latencyMs: number;
  steps: StepRecord[];
  finalSource?: { layout: string; styles: string };
}

const MANIFEST = {
  schemaVersion: VERSIONS.source,
  runtimeVersion: VERSIONS.runtime,
  policyVersion: VERSIONS.policy,
  entryPoint: 'Profile.tsx',
};

/** Mirrors the GenerationRun loop in Profiles: generate, validate, repair from findings, within a call budget. */
export async function runScenario(
  provider: ModelProvider,
  runtime: RuntimeDescriptor,
  profile: ScenarioFile['profile'],
  scenario: Scenario,
  maxCalls: number,
  maxTokens: number,
): Promise<ScenarioResult> {
  const result: ScenarioResult = {
    id: scenario.id,
    status: 'exhausted',
    validFirstTry: false,
    modelCalls: 0,
    inputTokens: 0,
    outputTokens: 0,
    latencyMs: 0,
    steps: [],
  };
  let previous: { layout: string; styles: string } | undefined;
  let feedback: WorkerDiagnostic[] = [];
  let providerRetries = 0;
  while (result.modelCalls < maxCalls && result.inputTokens + result.outputTokens < maxTokens) {
    result.modelCalls++;
    const claim: GenerationClaim = {
      runId: scenario.id,
      stepNumber: result.steps.length + 1,
      kind: previous || feedback.length > 0 ? 'repair' : 'generate',
      fencingToken: result.steps.length + 1,
      leaseExpiresAt: new Date().toISOString(),
      prompt: scenario.prompt,
      previousSource: previous
        ? { files: { 'Profile.tsx': previous.layout, 'styles.css': previous.styles } }
        : null,
      feedback,
      remainingTokens: maxTokens - result.inputTokens - result.outputTokens,
    };
    const report = await generateStep(provider, claim, AbortSignal.timeout(300_000));
    result.inputTokens += report.inputTokens;
    result.outputTokens += report.outputTokens;
    result.latencyMs += report.latencyMs;
    const step: StepRecord = {
      kind: claim.kind,
      outcome: report.outcome,
      diagnostics: report.diagnostics.map((d) => d.code),
      inputTokens: report.inputTokens,
      outputTokens: report.outputTokens,
      latencyMs: report.latencyMs,
    };
    result.steps.push(step);

    if (report.outcome === 'provider_error') {
      if (report.transient && providerRetries++ < 3) {
        result.modelCalls--;
        await new Promise((r) => setTimeout(r, 5000 * providerRetries));
        continue;
      }
      result.status = 'failed';
      return result;
    }
    if (report.outcome === 'invalid_output' || !report.files) {
      feedback = report.diagnostics;
      continue;
    }

    const files = { layout: report.files['Profile.tsx'], styles: report.files['styles.css'] };
    const build = await runSandboxed({
      source: { manifest: MANIFEST, files: report.files },
      data: { schemaVersion: VERSIONS.data, ...profile, sections: [] },
      runtime,
      framingOrigin: 'https://app.localhost:7443',
    });
    step.build = build.outcome;
    previous = files;
    result.finalSource = files;
    if (build.outcome === 'succeeded') {
      result.status = 'succeeded';
      result.validFirstTry = result.modelCalls === 1;
      return result;
    }
    feedback = build.diagnostics.map((d) => ({ ...d, severity: 'error' as const }));
    step.diagnostics = feedback.map((d) => d.code);
  }
  return result;
}

function summarize(results: ScenarioResult[]): Record<string, number> {
  const n = results.length || 1;
  const succeeded = results.filter((r) => r.status === 'succeeded');
  return {
    scenarios: results.length,
    successRate: succeeded.length / n,
    firstTryValidRate: results.filter((r) => r.validFirstTry).length / n,
    meanModelCallsWhenSucceeded:
      succeeded.reduce((s, r) => s + r.modelCalls, 0) / (succeeded.length || 1),
    totalInputTokens: results.reduce((s, r) => s + r.inputTokens, 0),
    totalOutputTokens: results.reduce((s, r) => s + r.outputTokens, 0),
    meanLatencyMs: results.reduce((s, r) => s + r.latencyMs, 0) / n,
  };
}

function argument(name: string): string | undefined {
  const index = process.argv.indexOf(name);
  return index >= 0 ? process.argv[index + 1] : undefined;
}

async function main(): Promise<void> {
  const provider = providerFromEnvironment();
  if (!provider)
    throw new Error('Set LLM_PROVIDER (and the other LLM_* variables) to choose a provider.');
  const here = dirname(fileURLToPath(import.meta.url));
  const root = resolve(here, '../../../../..');
  const file = JSON.parse(
    await readFile(resolve(root, 'runtime/worker/benchmark/scenarios.json'), 'utf8'),
  ) as ScenarioFile;
  const only = argument('--scenarios')?.split(',');
  const scenarios = only ? file.scenarios.filter((s) => only.includes(s.id)) : file.scenarios;
  const maxCalls = Number(argument('--max-calls') ?? 3);
  const maxTokens = Number(argument('--max-tokens') ?? 60_000);

  console.log(
    `${String(scenarios.length)} scenarios on ${provider.name}/${provider.model}: up to ${String(scenarios.length * maxCalls)} model calls and ${String(scenarios.length * maxTokens)} tokens.`,
  );
  if (!process.argv.includes('--yes')) {
    console.log('This spends provider credits. Re-run with --yes to start.');
    return;
  }

  const runtime = await buildRuntime();
  const results: ScenarioResult[] = [];
  for (const scenario of scenarios) {
    const outcome = await runScenario(
      provider,
      runtime,
      file.profile,
      scenario,
      maxCalls,
      maxTokens,
    );
    results.push(outcome);
    console.log(
      `${scenario.id.padEnd(20)} ${outcome.status.padEnd(9)} calls=${String(outcome.modelCalls)} tokens=${String(outcome.inputTokens + outcome.outputTokens)} ${outcome.steps.map((s) => s.build ?? s.outcome).join(' > ')}`,
    );
  }

  const report = {
    benchmarkVersion: file.version,
    promptVersion: PROMPT_VERSION,
    policyVersion: VERSIONS.policy,
    provider: provider.name,
    model: provider.model,
    maxCalls,
    maxTokens,
    startedAt: new Date().toISOString(),
    summary: summarize(results),
    results,
  };
  const outDir = resolve(root, argument('--out') ?? '.local/benchmarks');
  await mkdir(outDir, { recursive: true });
  const target = resolve(
    outDir,
    `${new Date().toISOString().replaceAll(':', '-')}-${provider.model.replace(/[^\w.-]/g, '_')}.json`,
  );
  await writeFile(target, JSON.stringify(report, null, 2) + '\n');
  console.log(JSON.stringify(report.summary, null, 2));
  console.log('Report: ' + target);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) await main();
