'use client';

import { useState } from 'react';
import { useRouter } from 'next/navigation';
import { rebuildLatest } from '@/shared/api/revisions';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { Spinner } from '@/shared/components/Spinner';
import { dateLocaleMap, useTranslation } from '@/shared/i18n';
import { Shell } from '@/features/account';
import type { CurrentUser } from '@/features/account/api';
import { useProfileData } from './useProfileData';
import { useProfileGeneration } from './useProfileGeneration';
import { useProfilePublication } from './useProfilePublication';
import { ProfileHeader } from './ProfileHeader';
import { PreviewSection } from './PreviewSection';
import { GenerationSection } from './GenerationSection';
import { PublicationSection } from './PublicationSection';
import { ContentSummarySection } from './ContentSummarySection';

export function ProfileDashboard({ user }: { user: CurrentUser }) {
  const router = useRouter();
  const { t, locale } = useTranslation();
  const p = t.profile;
  const data = useProfileData();
  const { setError, setNotice, setPreviewTarget, loadPage, showArtifactPreview } = data;
  const [busy, setBusy] = useState(false);
  const generation = useProfileGeneration({
    profile: data.profile,
    latestRevisionId: data.latestRevisionId,
    loadPage,
    setError,
    setNotice,
    setPreviewTarget,
    setBusy,
  });
  const publicationActions = useProfilePublication({
    profile: data.profile,
    page: data.page,
    publication: data.publication,
    history: data.history,
    loadPage,
    setPreviewTarget,
    showArtifactPreview,
    setError,
    setNotice,
  });
  const { profile, content } = data;

  if (profile === undefined || (profile && !content)) return <Spinner />;
  if (profile === null || !content) return <ErrorBanner message={data.error || p.loadError} />;

  async function rebuild(): Promise<void> {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const job = await rebuildLatest(profile!.id);
      if (!job) {
        setNotice(p.noRevision);
        return;
      }
      if (job.status === 'succeeded') {
        setNotice(p.rebuilt);
        publicationActions.setReviewOpen(false);
        setPreviewTarget(null);
        await loadPage(profile!.id);
      } else {
        setError(job.diagnostics[0]?.message ?? t.design.failed);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  const publicPage = data.publication?.moderationStatus === 'approved';
  const activePreview = data.previewTarget ?? (data.page ? { ...data.page, version: null } : null);
  const createdAt = new Date(profile.createdAt).toLocaleDateString(dateLocaleMap[locale], {
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  });

  return (
    <Shell user={user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <ProfileHeader
          profile={profile}
          content={content}
          publicPage={publicPage}
          createdAt={createdAt}
          onEditContent={() => router.push('/edit')}
          onOpenEditor={() => router.push('/editor')}
        />

        <div className="os-dashboard-grid">
          <PreviewSection
            activePreview={activePreview}
            previewTarget={data.previewTarget}
            previewLoading={data.previewLoading}
            latestRevisionId={data.latestRevisionId}
            page={data.page}
            onBackToCurrent={() => setPreviewTarget(null)}
            onRefresh={() => void data.refreshPage()}
            onRebuild={() => void rebuild()}
            onOpenEditor={() => router.push('/editor')}
          />

          <aside style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <GenerationSection
              latestRevisionId={data.latestRevisionId}
              generationMode={generation.generationMode}
              onModeChange={generation.changeMode}
              generationTemplate={generation.generationTemplate}
              onTemplateChange={generation.setGenerationTemplate}
              description={generation.description}
              onDescriptionChange={generation.setDescription}
              busy={busy}
              runActive={generation.runActive}
              run={generation.run}
              onGenerate={() => void generation.generate()}
              onStop={() => void generation.stop()}
              alternatives={generation.alternatives}
              content={content}
              applyingIdea={generation.applyingIdea}
              onChoose={(json, index) => void generation.applyIdea(json, index)}
              onOpenEditor={() => router.push('/editor')}
            />

            <PublicationSection state={publicationActions} rebuild={() => void rebuild()} />

            <ContentSummarySection
              content={content}
              handleDraft={data.handleDraft}
              onHandleDraftChange={data.setHandleDraft}
              handleSaving={data.handleSaving}
              onSaveHandle={() => void data.saveHandle()}
              onEditContent={() => router.push('/edit')}
              onRebuild={() => void rebuild()}
              busy={busy}
            />
          </aside>
        </div>

        {data.error && <ErrorBanner message={data.error} />}
        {data.notice && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14 }}>
            {data.notice}
          </p>
        )}
      </div>
    </Shell>
  );
}
