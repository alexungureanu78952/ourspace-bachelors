'use client';

import { useCallback, useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { getMyProfile, getProfileContent } from '@/shared/api/profiles';
import { createPreview, getLatestRevision } from '@/shared/api/revisions';
import type { Profile, ProfileContent } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import {
  getCurrentPage,
  getPublication,
  getPublicationHistory,
  updateHandle,
  type CurrentPage,
  type Publication,
  type PublicationAudit,
} from './api';

export type PreviewTarget = {
  artifactId: string;
  version: number;
  builtAt: string | null;
  url: string;
};

export function useProfileData() {
  const router = useRouter();
  const { t } = useTranslation();
  const p = t.profile;
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [content, setContent] = useState<ProfileContent | null>(null);
  const [page, setPage] = useState<CurrentPage | null>(null);
  const [latestRevisionId, setLatestRevisionId] = useState<string | null>(null);
  const [publication, setPublication] = useState<Publication | null>(null);
  const [history, setHistory] = useState<PublicationAudit[]>([]);
  const [previewTarget, setPreviewTarget] = useState<PreviewTarget | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const [handleDraft, setHandleDraft] = useState('');
  const [handleSaving, setHandleSaving] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const previewArtifactId = previewTarget?.artifactId ?? null;

  const loadPage = useCallback(async (profileId: string) => {
    const [current, latest, pub, audit] = await Promise.all([
      getCurrentPage(profileId),
      getLatestRevision(profileId),
      getPublication(profileId),
      getPublicationHistory(profileId),
    ]);
    setPage(current);
    setLatestRevisionId(latest?.id ?? null);
    setPublication(pub);
    setHistory(audit);
  }, []);

  useEffect(() => {
    (async () => {
      const loaded = await getMyProfile();
      if (!loaded) {
        router.replace('/create');
        return;
      }
      setProfile(loaded);
      const [loadedContent, current, latest, pub, audit] = await Promise.all([
        getProfileContent(loaded.id),
        getCurrentPage(loaded.id),
        getLatestRevision(loaded.id),
        getPublication(loaded.id),
        getPublicationHistory(loaded.id),
      ]);
      setContent(loadedContent.content);
      setPage(current);
      setLatestRevisionId(latest?.id ?? null);
      setPublication(pub);
      setHistory(audit);
    })().catch((caught) => {
      setProfile(null);
      setError(caught instanceof Error ? caught.message : p.loadError);
    });
  }, [router, p.loadError]);

  useEffect(() => {
    if (!profile) return;
    const refresh = (): void => {
      if (document.visibilityState === 'visible') {
        void loadPage(profile.id).catch(() => undefined);
      }
    };
    window.addEventListener('focus', refresh);
    document.addEventListener('visibilitychange', refresh);
    return () => {
      window.removeEventListener('focus', refresh);
      document.removeEventListener('visibilitychange', refresh);
    };
  }, [profile, loadPage]);

  useEffect(() => {
    if (!profile || !previewArtifactId) return;
    const renew = (): void => {
      if (document.visibilityState !== 'visible') return;
      void createPreview(previewArtifactId)
        .then((session) => {
          setPreviewTarget((current) =>
            current && current.artifactId === previewArtifactId
              ? { ...current, url: session.url }
              : current,
          );
        })
        .catch(() => undefined);
    };
    window.addEventListener('focus', renew);
    document.addEventListener('visibilitychange', renew);
    return () => {
      window.removeEventListener('focus', renew);
      document.removeEventListener('visibilitychange', renew);
    };
  }, [profile, previewArtifactId]);

  useEffect(() => {
    if (!profile) return;
    if (
      publication?.moderationStatus !== 'pending_ai' &&
      publication?.moderationStatus !== 'pending_human'
    ) {
      return;
    }
    const timer = window.setInterval(() => {
      if (document.visibilityState === 'visible') {
        void loadPage(profile.id).catch(() => undefined);
      }
    }, 4000);
    return () => window.clearInterval(timer);
  }, [profile, publication?.moderationStatus, loadPage]);

  useEffect(() => {
    if (profile) setHandleDraft(profile.handle);
  }, [profile]);

  async function refreshPage(): Promise<void> {
    try {
      await loadPage(profile!.id);
      setNotice('');
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.loadError);
    }
  }

  async function showArtifactPreview(
    artifactId: string,
    version: number,
    builtAt: string | null,
  ): Promise<void> {
    setPreviewLoading(true);
    try {
      const session = await createPreview(artifactId);
      setPreviewTarget({ artifactId, version, builtAt, url: session.url });
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.loadError);
    } finally {
      setPreviewLoading(false);
    }
  }

  async function saveHandle(): Promise<void> {
    setHandleSaving(true);
    setError('');
    try {
      const updated = await updateHandle(handleDraft);
      setProfile(updated);
      setNotice(p.handleSaved);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.create.fallbackError);
    } finally {
      setHandleSaving(false);
    }
  }

  return {
    profile,
    content,
    page,
    latestRevisionId,
    publication,
    history,
    previewTarget,
    setPreviewTarget,
    previewLoading,
    handleDraft,
    setHandleDraft,
    handleSaving,
    error,
    setError,
    notice,
    setNotice,
    loadPage,
    refreshPage,
    showArtifactPreview,
    saveHandle,
  };
}
