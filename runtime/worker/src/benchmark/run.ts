// Generation benchmark: runs fixed scenarios through the production prompt, provider adapter, sandboxed validator
// and repair loop, without the services. Usage (spends provider credits):
//   npm run benchmark -- --yes [--scenarios a,b] [--max-calls 3] [--semantic] [--out .local/benchmarks]
// --semantic adds one separate rubric model call per successful scenario.
// The provider comes from the same LLM_* environment variables as the generator service.
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { VERSIONS } from '../../../contracts/src/policy.js';
import { buildRuntime, buildRuntimeV2 } from '../../../profile-v1/runtime.js';
import type { ProfileDataV2 } from '../../../contracts/src/schemas.js';
import { generateStep } from '../generation/generate.js';
import { DOCUMENT_PROMPT_VERSION, PROMPT_VERSION } from '../generation/prompt.js';
import { generationTarget, providerFromEnvironment } from '../llm/config.js';
import type { GenerationTarget } from '../llm/config.js';
import type { ModelProvider } from '../llm/provider.js';
import type { GenerationClaim, GenerationContentItem, WorkerDiagnostic } from '../protocol.js';
import { runSandboxed } from '../sandbox.js';
import type { RuntimeDescriptor, RuntimeDescriptorV2 } from '../../../contracts/src/schemas.js';
import { evaluateScenario, RUBRIC_CRITERIA, RUBRIC_VERSION } from './rubric.js';
import type { SemanticEvaluation } from './rubric.js';

interface Scenario {
  id: string;
  prompt: string;
}

interface ScenarioFile {
  version: string;
  profile: { displayName: string; bio: string };
  content: Pick<ProfileDataV2, 'sections' | 'lists' | 'facts' | 'links'>;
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
  target: GenerationTarget;
  status: 'succeeded' | 'exhausted' | 'failed';
  validFirstTry: boolean;
  modelCalls: number;
  inputTokens: number;
  outputTokens: number;
  latencyMs: number;
  steps: StepRecord[];
  finalSource?: Record<string, string>;
  semantic?: SemanticEvaluation;
}

const CODE_MANIFEST = {
  schemaVersion: VERSIONS.source,
  runtimeVersion: VERSIONS.runtime,
  policyVersion: VERSIONS.policy,
  entryPoint: 'Profile.tsx',
};

const DOCUMENT_MANIFEST = {
  schemaVersion: VERSIONS.sourceV2,
  runtimeVersion: VERSIONS.runtimeV2,
  policyVersion: VERSIONS.policyV2,
  entryPoint: 'profile.json',
  authoring: 'document',
};

/** Mirrors the GenerationRun loop in Profiles: generate, validate, repair from findings, within a call budget. */
export async function runScenario(
  provider: ModelProvider,
  runtime: RuntimeDescriptor,
  runtimeV2: RuntimeDescriptorV2,
  profile: ScenarioFile['profile'],
  content: ScenarioFile['content'],
  scenario: Scenario,
  target: GenerationTarget,
  maxCalls: number,
  maxTokens: number,
  semantic = false,
): Promise<ScenarioResult> {
  const result: ScenarioResult = {
    id: scenario.id,
    target,
    status: 'exhausted',
    validFirstTry: false,
    modelCalls: 0,
    inputTokens: 0,
    outputTokens: 0,
    latencyMs: 0,
    steps: [],
  };
  const catalog: GenerationContentItem[] = [
    ...content.sections.map((item) => ({ type: 'section' as const, id: item.id })),
    ...content.lists.map((item) => ({ type: 'list' as const, id: item.id })),
    ...content.facts.map((item) => ({ type: 'facts' as const, id: item.id })),
  ];
  const dataV1 = { schemaVersion: VERSIONS.data, ...profile, sections: [] };
  const dataV2: ProfileDataV2 = {
    schemaVersion: VERSIONS.dataV2,
    ...profile,
    tagline: '',
    mood: '',
    ...content,
  };
  let previous: Record<string, string> | undefined;
  let feedback: WorkerDiagnostic[] = [];
  let providerRetries = 0;
  while (result.modelCalls < maxCalls && result.inputTokens + result.outputTokens < maxTokens) {
    result.modelCalls++;
    const claim: GenerationClaim = {
      runId: scenario.id,
      stepNumber: result.steps.length + 1,
      kind: previous || feedback.length > 0 ? 'repair' : 'generate',
      mode: 'document',
      templateId: null,
      fencingToken: result.steps.length + 1,
      leaseExpiresAt: new Date().toISOString(),
      prompt: scenario.prompt,
      previousSource: previous
        ? {
            manifest: target === 'document' ? DOCUMENT_MANIFEST : CODE_MANIFEST,
            files: previous,
          }
        : null,
      content: catalog,
      feedback,
      remainingTokens: maxTokens - result.inputTokens - result.outputTokens,
    };
    const report = await generateStep(provider, claim, AbortSignal.timeout(300_000), target);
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

    const files = report.files as Record<string, string>;
    const build = await runSandboxed({
      source:
        target === 'document'
          ? { manifest: DOCUMENT_MANIFEST, files }
          : { manifest: CODE_MANIFEST, files },
      data: target === 'document' ? dataV2 : dataV1,
      runtime: target === 'document' ? runtimeV2 : runtime,
      framingOrigin: 'https://app.localhost:7443',
    });
    step.build = build.outcome;
    previous = files;
    result.finalSource = files;
    if (build.outcome === 'succeeded') {
      result.status = 'succeeded';
      result.validFirstTry = result.modelCalls === 1;
      if (semantic)
        result.semantic = await evaluateScenario(provider, {
          prompt: scenario.prompt,
          target,
          files,
          sessionId: `${scenario.id}-semantic-rubric`,
        });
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
  const semantic = results.filter((r) => r.semantic);
  const scored = semantic.filter(
    (r): r is ScenarioResult & { semantic: SemanticEvaluation & { overall: number } } =>
      r.semantic?.status === 'scored' && r.semantic.overall !== undefined,
  );
  const mean = (values: number[]): number =>
    values.length === 0 ? 0 : values.reduce((sum, value) => sum + value, 0) / values.length;
  const summary: Record<string, number> = {
    scenarios: results.length,
    successRate: succeeded.length / n,
    firstTryValidRate: results.filter((r) => r.validFirstTry).length / n,
    meanModelCallsWhenSucceeded:
      succeeded.reduce((s, r) => s + r.modelCalls, 0) / (succeeded.length || 1),
    totalInputTokens: results.reduce((s, r) => s + r.inputTokens, 0),
    totalOutputTokens: results.reduce((s, r) => s + r.outputTokens, 0),
    meanLatencyMs: results.reduce((s, r) => s + r.latencyMs, 0) / n,
  };
  if (semantic.length > 0) {
    summary['semanticScenarios'] = semantic.length;
    summary['semanticScoredRate'] = scored.length / semantic.length;
    summary['semanticMeanOverall'] = mean(scored.map((r) => r.semantic.overall));
    summary['semanticInputTokens'] = semantic.reduce(
      (sum, r) => sum + (r.semantic?.inputTokens ?? 0),
      0,
    );
    summary['semanticOutputTokens'] = semantic.reduce(
      (sum, r) => sum + (r.semantic?.outputTokens ?? 0),
      0,
    );
    for (const criterion of RUBRIC_CRITERIA)
      summary['semanticMean_' + criterion] = mean(
        scored.map((r) => r.semantic.criteria?.[criterion] ?? 0),
      );
  }
  return summary;
}

function argument(name: string): string | undefined {
  const index = process.argv.indexOf(name);
  return index >= 0 ? process.argv[index + 1] : undefined;
}

function targetList(): GenerationTarget[] {
  const value = argument('--target');
  if (value === 'both') return ['document', 'code'];
  if (value === 'document' || value === 'code') return [value];
  if (value !== undefined) throw new Error('--target must be document, code or both.');
  return [generationTarget()];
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
  const targets = targetList();
  const maxCalls = Number(argument('--max-calls') ?? 3);
  const maxTokens = Number(argument('--max-tokens') ?? 60_000);
  const semantic = process.argv.includes('--semantic');

  console.log(
    `${String(scenarios.length)} scenarios × ${targets.join('+')} on ${provider.name}/${provider.model}: up to ${String(scenarios.length * targets.length * maxCalls)} model calls and ${String(scenarios.length * targets.length * maxTokens)} tokens${semantic ? ' plus one semantic rubric call per successful scenario' : ''}.`,
  );
  if (!process.argv.includes('--yes')) {
    console.log('This spends provider credits. Re-run with --yes to start.');
    return;
  }

  const [runtime, runtimeV2] = await Promise.all([buildRuntime(), buildRuntimeV2()]);
  const results: ScenarioResult[] = [];
  for (const target of targets) {
    for (const scenario of scenarios) {
      const outcome = await runScenario(
        provider,
        runtime,
        runtimeV2,
        file.profile,
        file.content,
        scenario,
        target,
        maxCalls,
        maxTokens,
        semantic,
      );
      results.push(outcome);
      const rubric =
        outcome.semantic?.status === 'scored'
          ? ` semantic=${outcome.semantic.overall?.toFixed(2)}`
          : outcome.semantic
            ? ` semantic=error(${outcome.semantic.error ?? 'unknown'})`
            : '';
      console.log(
        `${target.padEnd(8)} ${scenario.id.padEnd(20)} ${outcome.status.padEnd(9)} calls=${String(outcome.modelCalls)} tokens=${String(outcome.inputTokens + outcome.outputTokens)}${rubric} ${outcome.steps.map((s) => s.build ?? s.outcome).join(' > ')}`,
      );
    }
  }

  const report = {
    benchmarkVersion: file.version,
    promptVersions: {
      document: DOCUMENT_PROMPT_VERSION,
      code: PROMPT_VERSION,
    },
    policyVersions: { document: VERSIONS.policyV2, code: VERSIONS.policy },
    provider: provider.name,
    model: provider.model,
    maxCalls,
    maxTokens,
    startedAt: new Date().toISOString(),
    ...(semantic ? { rubricVersion: RUBRIC_VERSION } : {}),
    summary: summarize(results),
    byTarget: Object.fromEntries(
      targets.map((target) => [target, summarize(results.filter((r) => r.target === target))]),
    ),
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
