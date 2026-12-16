import assert from 'node:assert/strict';
import { test } from 'node:test';
import { evaluateScenario, RUBRIC_OUTPUT_SCHEMA, RUBRIC_VERSION } from '../src/benchmark/rubric.js';
import { ProviderError } from '../src/llm/provider.js';
import { ScriptedProvider } from '../src/llm/scripted.js';

const input = {
  prompt: 'Reproduce the Christmas Classic preset with gold stars on cranberry red.',
  target: 'document' as const,
  files: { 'profile.json': '{"schemaVersion":"profile-document-v1"}' },
};

void test('semantic rubric scores a design and records the structured request', async () => {
  const provider = new ScriptedProvider([
    {
      json: {
        styleAccuracy: 5,
        layoutFit: 4,
        readability: 4,
        briefAdherence: 5,
        notes: 'Faithful palette, backdrop and component treatment.',
      },
    },
  ]);
  const result = await evaluateScenario(provider, input);
  assert.equal(result.status, 'scored');
  assert.equal(result.rubricVersion, RUBRIC_VERSION);
  assert.equal(result.overall, 4.5);
  assert.deepEqual(result.criteria, {
    styleAccuracy: 5,
    layoutFit: 4,
    readability: 4,
    briefAdherence: 5,
  });
  assert.equal(result.notes, 'Faithful palette, backdrop and component treatment.');
  assert.equal(result.inputTokens, 1000);
  assert.equal(result.outputTokens, 400);
  assert.equal(provider.requests.length, 1);
  assert.equal(provider.requests[0]?.output, RUBRIC_OUTPUT_SCHEMA);
  assert.equal(provider.requests[0]?.sessionId, 'profile-semantic-rubric');
  assert.match(provider.requests[0]?.system ?? '', /styleAccuracy/);
  assert.match(provider.requests[0]?.user ?? '', /profile\.json/);
  assert.match(provider.requests[0]?.user ?? '', /Christmas Classic/);
});

void test('semantic rubric reports invalid, unusable and failed replies without throwing', async () => {
  const invalid = await evaluateScenario(
    new ScriptedProvider([
      {
        json: {
          styleAccuracy: 6,
          layoutFit: 4,
          readability: 4,
          briefAdherence: 5,
          notes: 'Out of range',
        },
      },
    ]),
    input,
  );
  assert.equal(invalid.status, 'error');
  assert.ok(invalid.error);

  const unusable = await evaluateScenario(new ScriptedProvider([{ unusable: 'malformed' }]), input);
  assert.equal(unusable.status, 'error');
  assert.match(unusable.error ?? '', /malformed/);

  const failed = await evaluateScenario(
    new ScriptedProvider([
      {
        error: new ProviderError('PROVIDER_RATE_LIMIT', 'slow down', true, {
          inputTokens: 5,
          outputTokens: 2,
        }),
      },
    ]),
    input,
  );
  assert.equal(failed.status, 'error');
  assert.equal(failed.error, 'slow down');
  assert.equal(failed.inputTokens, 5);
  assert.equal(failed.outputTokens, 2);
});
