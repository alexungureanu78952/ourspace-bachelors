import type { BuildDiagnostic } from '@/shared/api/types';

export type GenerationMode = 'document' | 'plan' | 'theme' | 'ranked' | 'repair';

export type GenerationRun = {
  id: string;
  status: 'queued' | 'generating' | 'building' | 'succeeded' | 'failed' | 'exhausted' | 'cancelled';
  mode: GenerationMode;
  templateId: string | null;
  modelCalls: number;
  maxModelCalls: number;
  tokensUsed: number;
  currentRevisionId: string | null;
  resultArtifactId: string | null;
  diagnostics: BuildDiagnostic[];
  alternatives: string[];
};

export const ACTIVE_RUN = new Set<GenerationRun['status']>(['queued', 'generating', 'building']);
