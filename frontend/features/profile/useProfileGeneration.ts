'use client';

import { useState, type Dispatch, type SetStateAction } from 'react';
import { TEMPLATES } from '../../../runtime/document/src/templates.js';
import { getBuild, createDocumentRevision, startBuild } from '@/shared/api/revisions';
import type { Profile } from '@/shared/api/types';
import { cancelGeneration, getGeneration, startGeneration } from '@/shared/generation/api';
import { ACTIVE_RUN, type GenerationMode, type GenerationRun } from '@/shared/generation/types';
import { useTranslation } from '@/shared/i18n';
import type { PreviewTarget } from './useProfileData';

export function useProfileGeneration({
  profile,
  latestRevisionId,
  loadPage,
  setError,
  setNotice,
  setPreviewTarget,
  setBusy,
}: {
  profile: Profile | null | undefined;
  latestRevisionId: string | null;
  loadPage: (profileId: string) => Promise<void>;
  setError: (message: string) => void;
  setNotice: (message: string) => void;
  setPreviewTarget: Dispatch<SetStateAction<PreviewTarget | null>>;
  setBusy: (busy: boolean) => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  const [description, setDescription] = useState('');
  const [generationMode, setGenerationMode] = useState<GenerationMode>('plan');
  const [generationTemplate, setGenerationTemplate] = useState<string>(TEMPLATES[0].id);
  const [alternatives, setAlternatives] = useState<string[]>([]);
  const [applyingIdea, setApplyingIdea] = useState(false);
  const [run, setRun] = useState<GenerationRun | null>(null);
  const runActive = run !== null && ACTIVE_RUN.has(run.status);

  async function generate(): Promise<void> {
    setBusy(true);
    setError('');
    setNotice('');
    setAlternatives([]);
    try {
      let current = await startGeneration(
        profile!.id,
        description,
        latestRevisionId,
        generationMode,
        generationMode === 'theme' ? generationTemplate : null,
      );
      setRun(current);
      for (let i = 0; i < 400 && ACTIVE_RUN.has(current.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, 1500));
        current = await getGeneration(current.id);
        setRun(current);
      }
      if (current.alternatives.length > 1) setAlternatives(current.alternatives);
      if (current.status === 'succeeded') {
        setNotice(p.aiDone);
        await loadPage(profile!.id);
      } else if (current.currentRevisionId) {
        setNotice(p.aiDone);
        await loadPage(profile!.id);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function applyIdea(json: string, index: number): Promise<void> {
    if (!profile) return;
    if (index === 0 && run?.status === 'succeeded') {
      setAlternatives([]);
      setPreviewTarget(null);
      setNotice(t.generation.ideaApplied);
      await loadPage(profile.id);
      return;
    }

    setApplyingIdea(true);
    setError('');
    setNotice('');
    try {
      const revision = await createDocumentRevision(
        profile.id,
        JSON.parse(json) as unknown,
        latestRevisionId,
      );
      let job = await startBuild(profile.id, revision.id);
      for (let i = 0; i < 120 && (job.status === 'queued' || job.status === 'running'); i++) {
        await new Promise((resolve) => setTimeout(resolve, 1000));
        job = await getBuild(job.id);
      }

      if (job.status === 'succeeded') {
        setAlternatives([]);
        setPreviewTarget(null);
        setNotice(t.generation.ideaApplied);
        await loadPage(profile.id);
      } else {
        setError(job.diagnostics[0]?.message ?? t.design.failed);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setApplyingIdea(false);
    }
  }

  async function stop(): Promise<void> {
    if (!run) return;
    try {
      setRun(await cancelGeneration(run.id));
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    }
  }

  function changeMode(next: GenerationMode): void {
    setGenerationMode(next);
    if (next === 'repair' && description.trim().length === 0) {
      setDescription(
        'Improve the current page and fix the build problems without changing the overall design.',
      );
    }
  }

  return {
    description,
    setDescription,
    generationMode,
    changeMode,
    generationTemplate,
    setGenerationTemplate,
    alternatives,
    applyingIdea,
    run,
    runActive,
    generate,
    applyIdea,
    stop,
  };
}
