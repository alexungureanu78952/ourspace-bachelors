import { postJson } from '@/shared/api/http';
import type { GenerationMode, GenerationRun } from './types';

export function startGeneration(
  profileId: string,
  prompt: string,
  baseRevisionId: string | null,
  mode: GenerationMode = 'document',
  templateId: string | null = null,
): Promise<GenerationRun> {
  return postJson<GenerationRun>(`/bff/profiles/${profileId}/generation-runs`, {
    prompt,
    baseRevisionId,
    mode,
    templateId,
  });
}

export async function getGeneration(runId: string): Promise<GenerationRun> {
  const res = await fetch(`/bff/generation-runs/${runId}`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading generation failed: ${res.status}`);
  return res.json() as Promise<GenerationRun>;
}

export function cancelGeneration(runId: string): Promise<GenerationRun> {
  return postJson<GenerationRun>(`/bff/generation-runs/${runId}/cancellation`);
}
