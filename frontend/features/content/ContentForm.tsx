'use client';

import { useState } from 'react';
import { getAvatarJob, updateProfileContent, uploadAvatar, VersionConflictError } from './api';
import { cleanContent } from './model';
import { BasicsSection } from './BasicsSection';
import { AvatarSection } from './AvatarSection';
import { SectionsSection } from './SectionsSection';
import { ListsSection } from './ListsSection';
import { FactsSection } from './FactsSection';
import { LinksSection } from './LinksSection';
import { rebuildLatest } from '@/shared/api/revisions';
import type { AvatarJob } from './api';
import type { ProfileContent } from '@/shared/api/types';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';

export function ContentForm({
  profileId,
  initial,
  initialVersion,
  onCancel,
  onViewPage,
  onOpenEditor,
}: {
  profileId: string;
  initial: ProfileContent;
  initialVersion: number;
  onCancel: () => void;
  onViewPage: () => void;
  onOpenEditor: () => void;
}) {
  const { t } = useTranslation();
  const e = t.edit;
  const [content, setContent] = useState(initial);
  const [version, setVersion] = useState(initialVersion);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const [status, setStatus] = useState('');
  const [loading, setLoading] = useState(false);
  const [avatarBusy, setAvatarBusy] = useState(false);
  const [avatarError, setAvatarError] = useState('');

  const update = <K extends keyof ProfileContent>(key: K, value: ProfileContent[K]): void => {
    setContent((current) => ({ ...current, [key]: value }));
    setSaved(false);
    setStatus('');
  };

  async function handleSubmit(event: React.FormEvent) {
    event.preventDefault();
    if (!content.displayName.trim()) {
      setError(e.displayNameRequired);
      return;
    }
    setLoading(true);
    setError('');
    setSaved(false);
    setStatus(e.submitting);
    const clean = cleanContent(content);
    try {
      const result = await updateProfileContent(profileId, version, clean);
      setContent(result.content);
      setVersion(result.version);
      setSaved(true);
      setStatus(e.updatingPage);

      // Content is embedded in the built page, so saving has to rebuild the current layout.
      const job = await rebuildLatest(profileId);
      if (!job) {
        setStatus('');
        setError(t.profile.noRevision);
        return;
      }
      if (job.status !== 'succeeded') {
        setStatus('');
        setError(job.diagnostics[0]?.message ?? e.fallbackError);
        return;
      }
      setStatus('');
      onViewPage();
    } catch (caught) {
      setStatus('');
      setError(
        caught instanceof VersionConflictError
          ? e.versionConflict
          : caught instanceof Error
            ? caught.message
            : e.fallbackError,
      );
    } finally {
      setLoading(false);
    }
  }

  async function uploadPicture(file: File): Promise<void> {
    setAvatarBusy(true);
    setAvatarError('');
    try {
      let job: AvatarJob = await uploadAvatar(profileId, file);
      for (let i = 0; i < 60 && (job.status === 'queued' || job.status === 'processing'); i++) {
        await new Promise((resolve) => setTimeout(resolve, 1000));
        job = await getAvatarJob(profileId, job.jobId);
      }
      if (job.status !== 'completed' || !job.assetId) {
        throw new Error(job.failureReason ?? e.avatarFailed);
      }
      update('avatar', {
        assetId: job.assetId,
        alt: content.avatar?.alt?.trim() || 'Profile picture',
      });
    } catch (caught) {
      setAvatarError(caught instanceof Error ? caught.message : e.avatarFailed);
    } finally {
      setAvatarBusy(false);
    }
  }

  return (
    <div>
      <h2 style={{ fontSize: 26, fontWeight: 800, marginBottom: 8 }}>{e.title}</h2>
      <p style={{ color: 'var(--text-muted)', fontSize: 14, marginBottom: 28, lineHeight: 1.5 }}>
        {e.subtitle}
      </p>

      {error && <ErrorBanner message={error} />}
      {status && (
        <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14, marginBottom: 16 }}>
          {status}
        </p>
      )}
      {saved && (
        <div
          style={{
            display: 'flex',
            gap: 10,
            alignItems: 'center',
            flexWrap: 'wrap',
            color: 'var(--text-muted)',
            fontSize: 14,
            marginBottom: 16,
          }}
        >
          <span>{e.saved}</span>
          <button type="button" onClick={onViewPage} style={ghostBtn}>
            {t.profile.yourPage}
          </button>
          <button type="button" onClick={onOpenEditor} style={ghostBtn}>
            {t.profile.openEditor}
          </button>
        </div>
      )}

      <form
        onSubmit={(event) => void handleSubmit(event)}
        style={{ display: 'flex', flexDirection: 'column', gap: 26 }}
      >
        <BasicsSection e={e} content={content} update={update} />

        <AvatarSection
          e={e}
          content={content}
          avatarBusy={avatarBusy}
          avatarError={avatarError}
          onUpload={(file) => void uploadPicture(file)}
          onRemove={() => update('avatar', null)}
          onAltChange={(alt) => update('avatar', { ...content.avatar!, alt })}
        />

        <SectionsSection e={e} content={content} update={update} />

        <ListsSection e={e} content={content} update={update} />

        <FactsSection e={e} content={content} update={update} />

        <LinksSection e={e} content={content} update={update} />

        <div style={{ display: 'flex', gap: 12, alignItems: 'center' }}>
          <button
            type="submit"
            disabled={loading}
            style={{
              ...accentBtn,
              opacity: loading ? 0.65 : 1,
              cursor: loading ? 'not-allowed' : 'pointer',
            }}
          >
            {loading ? e.submitting : e.submit}
          </button>
          <button type="button" onClick={onCancel} style={ghostBtn} disabled={loading}>
            {e.cancel}
          </button>
        </div>
      </form>
    </div>
  );
}
