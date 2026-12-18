'use client';

import {
  useEffect,
  useRef,
  useState,
  type Dispatch,
  type RefObject,
  type SetStateAction,
} from 'react';
import { createPreview } from '@/shared/api/revisions';
import type { Profile } from '@/shared/api/types';
import { appealModeration } from '@/features/moderation/api';
import { useTranslation } from '@/shared/i18n';
import {
  PublicationError,
  getPublicationValidation,
  publishArtifact,
  restorePublication,
  type CurrentPage,
  type Publication,
  type PublicationAudit,
  type PublicationValidation,
} from './api';
import type { PreviewTarget } from './useProfileData';

export function useProfilePublication({
  profile,
  page,
  publication,
  history,
  loadPage,
  setPreviewTarget,
  showArtifactPreview,
  setError,
  setNotice,
}: {
  profile: Profile | null | undefined;
  page: CurrentPage | null;
  publication: Publication | null;
  history: PublicationAudit[];
  loadPage: (profileId: string) => Promise<void>;
  setPreviewTarget: Dispatch<SetStateAction<PreviewTarget | null>>;
  showArtifactPreview: (
    artifactId: string,
    version: number,
    builtAt: string | null,
  ) => Promise<void>;
  setError: (message: string) => void;
  setNotice: (message: string) => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  const [pendingRestore, setPendingRestore] = useState<PublicationAudit | null>(null);
  const [restoring, setRestoring] = useState(false);
  const [validation, setValidation] = useState<PublicationValidation | null>(null);
  const [reviewArtifactId, setReviewArtifactId] = useState<string | null>(null);
  const [reviewOpen, setReviewOpen] = useState(false);
  const [reviewError, setReviewError] = useState('');
  const [acceptModeration, setAcceptModeration] = useState(false);
  const [acceptWarnings, setAcceptWarnings] = useState(false);
  const [publishing, setPublishing] = useState(false);
  const [unpublishing, setUnpublishing] = useState(false);
  const [confirmingUnpublish, setConfirmingUnpublish] = useState(false);
  const reviewRef: RefObject<HTMLDivElement | null> = useRef<HTMLDivElement | null>(null);
  const [appealNotes, setAppealNotes] = useState('');
  const [appealing, setAppealing] = useState(false);

  useEffect(() => {
    if (!reviewOpen) return;
    reviewRef.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }, [reviewOpen, validation, reviewError]);

  async function loadValidation(artifactId: string): Promise<void> {
    setReviewError('');
    setValidation(null);
    try {
      setValidation(await getPublicationValidation(profile!.id, artifactId));
    } catch (caught) {
      setReviewError(caught instanceof Error ? caught.message : p.loadError);
    }
  }

  async function openReview(artifactId: string | null = page?.artifactId ?? null): Promise<void> {
    if (!artifactId) return;
    setReviewArtifactId(artifactId);
    setReviewOpen(true);
    setAcceptModeration(false);
    setAcceptWarnings(false);
    setError('');
    await loadValidation(artifactId);
  }

  async function publish(): Promise<void> {
    if (!reviewArtifactId || !publication) return;
    const artifactId = reviewArtifactId;
    const builtAt = validation?.builtAt ?? page?.builtAt ?? null;
    setPublishing(true);
    setError('');
    try {
      const updated = await publishArtifact(
        profile!.id,
        publication.version,
        artifactId,
        acceptWarnings,
        acceptModeration,
      );
      setReviewOpen(false);
      setReviewArtifactId(null);
      await loadPage(profile!.id);
      setNotice(p.publishedNotice);
      // The latest build may be newer than what was just published; keep the preview on the published
      // artifact so the owner sees the page that actually went live, including restored versions.
      try {
        const session = await createPreview(artifactId);
        setPreviewTarget({ artifactId, version: updated.version, builtAt, url: session.url });
      } catch {
        setPreviewTarget(null);
      }
    } catch (caught) {
      if (caught instanceof PublicationError && caught.validation) setValidation(caught.validation);
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setPublishing(false);
    }
  }

  async function unpublish(): Promise<void> {
    if (!publication?.artifactId) return;
    setUnpublishing(true);
    setError('');
    try {
      await publishArtifact(profile!.id, publication.version, null, false, false);
      setConfirmingUnpublish(false);
      setPreviewTarget(null);
      await loadPage(profile!.id);
      setNotice(p.notPublished);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setUnpublishing(false);
    }
  }

  function restore(item: PublicationAudit): void {
    if (!item.newArtifactId) return;
    setConfirmingUnpublish(false);
    setReviewOpen(false);
    setReviewArtifactId(null);
    setPendingRestore(item);
    void showArtifactPreview(
      item.newArtifactId,
      item.publicationVersion,
      item.newArtifactCreatedAt ?? null,
    );
  }

  async function confirmRestore(): Promise<void> {
    if (!pendingRestore?.newArtifactId || !publication) return;
    const artifactId = pendingRestore.newArtifactId;
    const version = pendingRestore.publicationVersion;
    const builtAt = pendingRestore.newArtifactCreatedAt ?? null;
    setRestoring(true);
    setError('');
    setNotice('');
    try {
      await restorePublication(profile!.id, publication.version, artifactId);
      setPendingRestore(null);
      await loadPage(profile!.id);
      const session = await createPreview(artifactId);
      setPreviewTarget({ artifactId, version, builtAt, url: session.url });
      setNotice(p.restoredNotice);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.loadError);
    } finally {
      setRestoring(false);
    }
  }

  function cancelRestore(): void {
    setPendingRestore(null);
    setPreviewTarget(null);
  }

  function reviewCurrent(): void {
    setPreviewTarget(null);
    void openReview();
  }

  async function submitAppeal(): Promise<void> {
    if (!publication?.moderationReviewId || appealNotes.trim().length === 0) return;
    setAppealing(true);
    setError('');
    setNotice('');
    try {
      await appealModeration(publication.moderationReviewId, appealNotes.trim());
      setAppealNotes('');
      setNotice(p.appealSent);
      await loadPage(profile!.id);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : t.design.fallbackError);
    } finally {
      setAppealing(false);
    }
  }

  return {
    page,
    publication,
    history,
    pendingRestore,
    restoring,
    validation,
    reviewArtifactId,
    reviewOpen,
    setReviewOpen,
    reviewError,
    acceptModeration,
    setAcceptModeration,
    acceptWarnings,
    setAcceptWarnings,
    publishing,
    unpublishing,
    confirmingUnpublish,
    setConfirmingUnpublish,
    appealNotes,
    setAppealNotes,
    appealing,
    reviewRef,
    loadValidation,
    publish,
    unpublish,
    restore,
    confirmRestore,
    reviewCurrent,
    cancelRestore,
    submitAppeal,
  };
}

export type ProfilePublicationState = ReturnType<typeof useProfilePublication>;
