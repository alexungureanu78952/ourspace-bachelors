'use client';

import { useCallback, useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import {
  appealModeration,
  assetUrl,
  cancelGeneration,
  createDocumentRevision,
  createPreview,
  getBuild,
  getCurrentPage,
  getGeneration,
  getLatestRevision,
  getMyProfile,
  getProfileContent,
  getPublication,
  getPublicationHistory,
  getPublicationValidation,
  publishArtifact,
  rebuildLatest,
  restorePublication,
  startBuild,
  startGeneration,
  updateHandle,
  PublicationError,
  type CurrentPage,
  type GenerationMode,
  type GenerationRun,
  type Profile,
  type ProfileContent,
  type Publication,
  type PublicationAudit,
  type PublicationValidation,
} from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  accentBtn,
  ghostBtn,
  input,
  label,
} from '../../components/shared';
import { useTranslation, dateLocaleMap } from '../../lib/i18n';
import { GenerationModePicker } from '../../components/generation';
import { IdeaComparison } from '../../components/idea-comparison';
import { TEMPLATES } from '../../../runtime/document/src/templates.js';

const ACTIVE_RUN = new Set<GenerationRun['status']>(['queued', 'generating', 'building']);

export default function ProfilePage() {
  const auth = useAuth();
  const router = useRouter();
  const { t, locale } = useTranslation();
  const p = t.profile;
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [content, setContent] = useState<ProfileContent | null>(null);
  const [page, setPage] = useState<CurrentPage | null>(null);
  const [latestRevisionId, setLatestRevisionId] = useState<string | null>(null);
  const [publication, setPublication] = useState<Publication | null>(null);
  const [history, setHistory] = useState<PublicationAudit[]>([]);
  const [previewTarget, setPreviewTarget] = useState<{
    artifactId: string;
    version: number;
    builtAt: string | null;
    url: string;
  } | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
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
  const reviewRef = useRef<HTMLDivElement | null>(null);
  const [handleDraft, setHandleDraft] = useState('');
  const [handleSaving, setHandleSaving] = useState(false);
  const [appealNotes, setAppealNotes] = useState('');
  const [appealing, setAppealing] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [description, setDescription] = useState('');
  const [generationMode, setGenerationMode] = useState<GenerationMode>('plan');
  const [generationTemplate, setGenerationTemplate] = useState<string>(TEMPLATES[0].id);
  const [alternatives, setAlternatives] = useState<string[]>([]);
  const [applyingIdea, setApplyingIdea] = useState(false);
  const [run, setRun] = useState<GenerationRun | null>(null);
  const [busy, setBusy] = useState(false);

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
    if (auth.kind !== 'ready') return;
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
  }, [auth.kind, router, p.loadError]);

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

  useEffect(() => {
    if (!reviewOpen) return;
    reviewRef.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }, [reviewOpen, validation, reviewError]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined || (profile && !content)) return <Spinner />;
  if (profile === null || !content) return <ErrorBanner message={error || p.loadError} />;

  const runActive = run !== null && ACTIVE_RUN.has(run.status);
  const publicPage = publication?.moderationStatus === 'approved';
  const revoked = publication?.moderationReason?.startsWith('Revoked') ?? false;
  const activePreview: {
    artifactId: string;
    version: number | null;
    builtAt: string | null;
    url: string;
  } | null = previewTarget ?? (page ? { ...page, version: null } : null);
  const createdAt = new Date(profile.createdAt).toLocaleDateString(dateLocaleMap[locale], {
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  });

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

  async function refreshPage(): Promise<void> {
    try {
      await loadPage(profile!.id);
      setNotice('');
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.loadError);
    }
  }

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

  function reviewCurrent(): void {
    setPreviewTarget(null);
    void openReview();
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
        setReviewOpen(false);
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

  return (
    <Shell user={auth.user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <header
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'flex-start',
            gap: 16,
            flexWrap: 'wrap',
          }}
        >
          <div style={{ display: 'flex', gap: 14, alignItems: 'center' }}>
            {content.avatar && (
              <img
                src={assetUrl(content.avatar.assetId)}
                alt={content.avatar.alt}
                style={{
                  width: 64,
                  height: 64,
                  objectFit: 'cover',
                  borderRadius: '50%',
                  border: '1px solid var(--border)',
                }}
              />
            )}
            <div>
              <h1 style={{ fontSize: 28, fontWeight: 800 }}>{p.yourPage}</h1>
              <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4 }}>
                {profile.displayName}
                {content.tagline ? ' · ' + content.tagline : ''} · {p.created} {createdAt} ·{' '}
                {publicPage ? (
                  <a
                    href={`/p/${encodeURIComponent(profile.handle)}`}
                    target="_blank"
                    rel="noreferrer"
                  >
                    {profile.handle}
                  </a>
                ) : (
                  <span title={p.notPublished}>{profile.handle}</span>
                )}
              </p>
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button onClick={() => router.push('/edit')} style={ghostBtn}>
              {p.editContent}
            </button>
            <button onClick={() => router.push('/editor')} style={accentBtn}>
              {p.openEditor}
            </button>
          </div>
        </header>

        <div className="os-dashboard-grid">
          <section style={panel}>
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                gap: 10,
                alignItems: 'center',
                flexWrap: 'wrap',
                marginBottom: 12,
              }}
            >
              <h2 style={heading}>{p.yourPage}</h2>
              {activePreview && (
                <span
                  style={{
                    color: 'var(--text-muted)',
                    fontSize: 12,
                    display: 'flex',
                    alignItems: 'center',
                    gap: 8,
                    flexWrap: 'wrap',
                  }}
                >
                  {previewTarget?.version != null ? (
                    <>
                      {p.previewing} v{previewTarget.version}
                      {previewTarget.builtAt
                        ? ' · ' +
                          new Date(previewTarget.builtAt).toLocaleString(dateLocaleMap[locale])
                        : ''}
                      <button onClick={() => setPreviewTarget(null)} style={ghostBtn}>
                        {p.backToCurrent}
                      </button>
                    </>
                  ) : (
                    <>
                      {p.lastBuilt}{' '}
                      {activePreview.builtAt
                        ? new Date(activePreview.builtAt).toLocaleString(dateLocaleMap[locale])
                        : ''}
                    </>
                  )}
                  <button onClick={() => void refreshPage()} style={ghostBtn}>
                    {p.refresh}
                  </button>
                  <a href={activePreview.url} target="_blank" rel="noreferrer">
                    {p.viewFull}
                  </a>
                </span>
              )}
            </div>

            {activePreview ? (
              <>
                <iframe
                  key={activePreview.artifactId + activePreview.url}
                  title={p.yourPage}
                  sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox"
                  src={activePreview.url}
                  className="os-preview-frame"
                />
                <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 8 }}>
                  {previewLoading ? p.previewLoading : p.privatePreview}
                </p>
                {!previewTarget &&
                  latestRevisionId &&
                  page &&
                  latestRevisionId !== page.revisionId && (
                    <p
                      role="status"
                      style={{
                        color: 'var(--text-muted)',
                        fontSize: 13,
                        marginTop: 6,
                        display: 'flex',
                        gap: 8,
                        alignItems: 'center',
                        flexWrap: 'wrap',
                      }}
                    >
                      {p.draftNewer}
                      <button onClick={() => void rebuild()} style={ghostBtn}>
                        {p.rebuild}
                      </button>
                    </p>
                  )}
              </>
            ) : (
              <div
                style={{
                  border: '1px dashed var(--border)',
                  borderRadius: 12,
                  padding: '56px 24px',
                  textAlign: 'center',
                  display: 'flex',
                  flexDirection: 'column',
                  alignItems: 'center',
                  gap: 10,
                }}
              >
                <h3 style={{ fontSize: 18, fontWeight: 700 }}>{p.emptyTitle}</h3>
                <p style={{ color: 'var(--text-muted)', fontSize: 14, maxWidth: 460 }}>
                  {p.emptyBody}
                </p>
                <button onClick={() => router.push('/editor')} style={accentBtn}>
                  {p.openEditor}
                </button>
              </div>
            )}
          </section>

          <aside style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section style={panel}>
              <h2 style={heading}>{p.aiTitle}</h2>
              <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>
                {p.aiHint}
              </p>
              <div style={{ marginTop: 10 }}>
                <GenerationModePicker
                  mode={generationMode}
                  canRepair={Boolean(latestRevisionId)}
                  onChange={(next) => {
                    setGenerationMode(next);
                    if (next === 'repair' && description.trim().length === 0) {
                      setDescription(
                        'Improve the current page and fix the build problems without changing the overall design.',
                      );
                    }
                  }}
                />
              </div>
              {generationMode === 'theme' && (
                <div style={{ marginTop: 8 }}>
                  <label htmlFor="generation-template" style={label}>
                    {t.generation.templates}
                  </label>
                  <select
                    id="generation-template"
                    value={generationTemplate}
                    onChange={(event) => setGenerationTemplate(event.target.value)}
                    style={input}
                  >
                    {(['core', 'retro', 'modern', 'seasonal'] as const).map((category) => (
                      <optgroup key={category} label={t.generation.filters[category]}>
                        {TEMPLATES.filter((template) => template.category === category).map(
                          (template) => (
                            <option key={template.id} value={template.id}>
                              {template.name} · {template.era}
                            </option>
                          ),
                        )}
                      </optgroup>
                    ))}
                  </select>
                  <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 8 }}>
                    <Link href="/gallery" style={{ color: 'var(--accent)' }}>
                      {t.gallery.open}
                    </Link>{' '}
                    — {t.gallery.openHint}
                  </p>
                </div>
              )}
              <textarea
                aria-label={p.aiTitle}
                value={description}
                onChange={(event) => setDescription(event.target.value)}
                rows={4}
                maxLength={2000}
                placeholder={p.aiPlaceholder}
                style={{ ...input, resize: 'vertical', marginTop: 10 }}
              />
              <div style={{ display: 'flex', gap: 8, marginTop: 10, flexWrap: 'wrap' }}>
                <button
                  onClick={() => void generate()}
                  disabled={busy || runActive || description.trim().length === 0}
                  style={accentBtn}
                >
                  {t.design.ai.generate}
                </button>
                {runActive && (
                  <button onClick={() => void stop()} style={ghostBtn}>
                    {t.design.ai.cancel}
                  </button>
                )}
              </div>
              {run && (
                <p
                  aria-live="polite"
                  style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 10 }}
                >
                  {runActive &&
                    run.modelCalls > 0 &&
                    `${t.design.ai.attempt} ${run.modelCalls}/${run.maxModelCalls} · `}
                  {t.design.ai[run.status]}
                  {run.status === 'exhausted' && run.diagnostics[0]
                    ? ` ${run.diagnostics[0].message}`
                    : ''}
                </p>
              )}
              {run && !runActive && run.currentRevisionId && (
                <button
                  onClick={() => router.push('/editor')}
                  style={{ ...ghostBtn, marginTop: 10 }}
                >
                  {p.openEditor}
                </button>
              )}
              {alternatives.length > 1 && (
                <div style={{ marginTop: 14 }}>
                  <IdeaComparison
                    alternatives={alternatives}
                    content={content}
                    busy={applyingIdea}
                    onChoose={(json, index) => void applyIdea(json, index)}
                  />
                </div>
              )}
            </section>

            <section style={panel}>
              <h2 style={heading}>{p.publication}</h2>
              <p style={{ color: 'var(--text-muted)', fontSize: 13, marginBottom: 10 }}>
                {publication?.artifactId
                  ? publication.moderationStatus === 'approved'
                    ? `${p.published} · v${publication.version}`
                    : publication.moderationStatus === 'rejected'
                      ? p.moderationRejected
                      : publication.moderationStatus === 'pending_human'
                        ? p.pendingHuman
                        : p.pendingAi
                  : p.notPublished}
              </p>
              {publication?.moderationStatus === 'rejected' && publication.moderationReason && (
                <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 10 }}>
                  {p.moderationReason}: {publication.moderationReason}
                </p>
              )}
              {publication?.moderationStatus === 'rejected' &&
                publication.moderationReviewId &&
                !revoked && (
                  <div style={{ display: 'grid', gap: 8, marginBottom: 12 }}>
                    <p style={{ color: 'var(--text-muted)', fontSize: 12, lineHeight: 1.5 }}>
                      {p.appealHint}
                    </p>
                    <textarea
                      aria-label={p.appeal}
                      value={appealNotes}
                      onChange={(event) => setAppealNotes(event.target.value)}
                      rows={3}
                      maxLength={2000}
                      placeholder={p.appealPlaceholder}
                      style={{ ...input, resize: 'vertical' }}
                    />
                    <button
                      onClick={() => void submitAppeal()}
                      disabled={appealing || appealNotes.trim().length === 0}
                      style={ghostBtn}
                    >
                      {appealing ? p.appealing : p.appeal}
                    </button>
                  </div>
                )}
              <p
                style={{
                  color: 'var(--text-muted)',
                  fontSize: 12,
                  lineHeight: 1.5,
                  marginBottom: 10,
                }}
              >
                {p.moderationNote}
              </p>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                {page && (
                  <button onClick={reviewCurrent} style={ghostBtn}>
                    {p.reviewPublish}
                  </button>
                )}
                {publication?.artifactId && !confirmingUnpublish && (
                  <button
                    onClick={() => setConfirmingUnpublish(true)}
                    disabled={unpublishing}
                    style={ghostBtn}
                  >
                    {unpublishing ? p.unpublishing : p.unpublish}
                  </button>
                )}
              </div>
              {confirmingUnpublish && publication?.artifactId && (
                <div
                  style={{
                    marginTop: 10,
                    padding: '10px 12px',
                    border: '1px solid var(--border)',
                    borderRadius: 8,
                    display: 'grid',
                    gap: 8,
                  }}
                >
                  <p style={{ fontSize: 13, color: 'var(--text-muted)' }}>{p.unpublishConfirm}</p>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    <button
                      onClick={() => void unpublish()}
                      disabled={unpublishing}
                      style={ghostBtn}
                    >
                      {unpublishing ? p.unpublishing : p.unpublish}
                    </button>
                    <button
                      onClick={() => setConfirmingUnpublish(false)}
                      disabled={unpublishing}
                      style={ghostBtn}
                    >
                      {p.cancel}
                    </button>
                  </div>
                </div>
              )}
              {pendingRestore && (
                <div
                  style={{
                    marginTop: 10,
                    padding: '10px 12px',
                    border: '1px solid var(--border)',
                    borderRadius: 8,
                    display: 'grid',
                    gap: 8,
                  }}
                >
                  <p style={{ fontSize: 13, color: 'var(--text-muted)' }}>
                    {p.restorePrompt} (v{pendingRestore.publicationVersion})
                  </p>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    <button
                      onClick={() => void confirmRestore()}
                      disabled={restoring}
                      style={ghostBtn}
                    >
                      {restoring ? p.restoring : p.restore}
                    </button>
                    <button
                      onClick={() => {
                        setPendingRestore(null);
                        setPreviewTarget(null);
                      }}
                      disabled={restoring}
                      style={ghostBtn}
                    >
                      {p.cancel}
                    </button>
                  </div>
                </div>
              )}
              {reviewOpen && (
                <div ref={reviewRef} style={{ marginTop: 14, display: 'grid', gap: 10 }}>
                  {reviewError ? (
                    <div>
                      <p role="alert" style={{ fontSize: 13, color: 'var(--error-text)' }}>
                        {reviewError}
                      </p>
                      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 8 }}>
                        <button
                          onClick={() => reviewArtifactId && void loadValidation(reviewArtifactId)}
                          style={ghostBtn}
                        >
                          {p.retry}
                        </button>
                        <button onClick={() => setReviewOpen(false)} style={ghostBtn}>
                          {p.close}
                        </button>
                      </div>
                    </div>
                  ) : !validation ? (
                    <p style={{ fontSize: 13 }}>{t.design.saving}</p>
                  ) : (
                    <>
                      {validation.errors.length > 0 && (
                        <div>
                          <strong style={{ fontSize: 13, color: 'var(--error-text)' }}>
                            {p.validationErrors}
                          </strong>
                          <ul style={{ paddingLeft: 18, fontSize: 12, marginTop: 6 }}>
                            {validation.errors.map((item, index) => (
                              <li key={index}>{item.message}</li>
                            ))}
                          </ul>
                          {validation.errors.some((item) => item.code === 'CONTENT_STALE') && (
                            <button onClick={() => void rebuild()} style={ghostBtn}>
                              {p.rebuild}
                            </button>
                          )}
                        </div>
                      )}
                      {validation.warnings.length > 0 && (
                        <div>
                          <strong style={{ fontSize: 13, color: 'var(--warning-text)' }}>
                            {p.validationWarnings}
                          </strong>
                          <ul style={{ paddingLeft: 18, fontSize: 12, marginTop: 6 }}>
                            {validation.warnings.map((item, index) => (
                              <li key={index}>{item.message}</li>
                            ))}
                          </ul>
                          <label style={{ fontSize: 12, display: 'flex', gap: 6 }}>
                            <input
                              type="checkbox"
                              checked={acceptWarnings}
                              onChange={(event) => setAcceptWarnings(event.target.checked)}
                            />
                            {p.warningsConsent}
                          </label>
                        </div>
                      )}
                      <label style={{ fontSize: 12, display: 'flex', gap: 6 }}>
                        <input
                          type="checkbox"
                          checked={acceptModeration}
                          onChange={(event) => setAcceptModeration(event.target.checked)}
                        />
                        {p.moderationConsent}
                      </label>
                      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                        <button
                          onClick={() => void publish()}
                          disabled={
                            publishing ||
                            !acceptModeration ||
                            validation.errors.length > 0 ||
                            (validation.warnings.length > 0 && !acceptWarnings)
                          }
                          style={accentBtn}
                        >
                          {publishing ? p.publishing : p.publishNow}
                        </button>
                        <button onClick={() => setReviewOpen(false)} style={ghostBtn}>
                          {p.close}
                        </button>
                      </div>
                    </>
                  )}
                </div>
              )}

              <div
                style={{
                  marginTop: 18,
                  paddingTop: 14,
                  borderTop: '1px solid var(--border)',
                }}
              >
                <h3 style={{ ...heading, marginBottom: 4 }}>{p.history}</h3>
                <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 10 }}>
                  {p.restoreHint}
                </p>
                {history.length === 0 ? (
                  <p style={{ color: 'var(--text-muted)', fontSize: 13 }}>{p.historyEmpty}</p>
                ) : (
                  <div style={{ display: 'grid', gap: 8 }}>
                    {history.map((item) => {
                      const current = item.newArtifactId === publication?.artifactId;
                      return (
                        <div
                          key={item.id}
                          style={{
                            display: 'flex',
                            justifyContent: 'space-between',
                            alignItems: 'center',
                            gap: 10,
                            flexWrap: 'wrap',
                            padding: '8px 10px',
                            border: '1px solid var(--border)',
                            borderRadius: 8,
                            background: current ? 'var(--surface-2)' : 'transparent',
                          }}
                        >
                          <div style={{ minWidth: 0 }}>
                            <strong style={{ fontSize: 13, textTransform: 'capitalize' }}>
                              {item.action}
                            </strong>
                            <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                              {' '}
                              · v{item.publicationVersion} ·{' '}
                              {new Date(item.createdAt).toLocaleString(dateLocaleMap[locale])}
                            </span>
                            <span
                              style={{
                                display: 'block',
                                color: 'var(--text-muted)',
                                fontSize: 11,
                              }}
                            >
                              {item.newArtifactId
                                ? item.newArtifactId.slice(0, 8) +
                                  (item.newArtifactCreatedAt
                                    ? ` · built ${new Date(
                                        item.newArtifactCreatedAt,
                                      ).toLocaleString(dateLocaleMap[locale])}`
                                    : '') +
                                  (item.newArtifactPurged ? ' · ' + p.cold : '')
                                : '—'}
                            </span>
                          </div>
                          {current ? (
                            <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                              {p.currentVersion}
                            </span>
                          ) : item.newArtifactId ? (
                            <button
                              onClick={() => restore(item)}
                              style={ghostBtn}
                              title={item.newArtifactPurged ? p.coldHint : undefined}
                            >
                              {p.restore}
                            </button>
                          ) : null}
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>
            </section>

            <section style={panel}>
              <h2 style={heading}>{p.editContent}</h2>
              <form
                onSubmit={(event) => {
                  event.preventDefault();
                  void saveHandle();
                }}
                style={{ display: 'flex', gap: 8, alignItems: 'flex-end', marginBottom: 12 }}
              >
                <div style={{ flex: 1, minWidth: 0 }}>
                  <label htmlFor="public-handle" style={label}>
                    {p.publicAddress}
                  </label>
                  <input
                    id="public-handle"
                    value={handleDraft}
                    onChange={(event) => setHandleDraft(event.target.value.toLowerCase())}
                    maxLength={30}
                    pattern="[a-z0-9](?:[a-z0-9-]{1,28}[a-z0-9])?"
                    style={input}
                  />
                </div>
                <button type="submit" disabled={handleSaving} style={ghostBtn}>
                  {p.saveHandle}
                </button>
              </form>
              <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 12 }}>
                {p.handleAliasHint}
              </p>
              {content.tagline && (
                <p style={{ fontSize: 15, fontWeight: 600, marginBottom: 4 }}>{content.tagline}</p>
              )}
              {content.mood && (
                <p style={{ color: 'var(--text-muted)', fontSize: 13, marginBottom: 8 }}>
                  {t.edit.mood}: {content.mood}
                </p>
              )}
              {content.bio && (
                <p
                  style={{
                    color: 'var(--text-muted)',
                    fontSize: 14,
                    lineHeight: 1.55,
                    marginBottom: 10,
                  }}
                >
                  {content.bio.length > 180 ? content.bio.slice(0, 177) + '…' : content.bio}
                </p>
              )}
              {content.sections.length === 0 &&
              content.lists.length === 0 &&
              content.facts.length === 0 &&
              content.links.length === 0 ? (
                <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>
                  {p.noContent}
                </p>
              ) : (
                <div style={{ display: 'grid', gap: 10, marginTop: 8 }}>
                  {content.sections.length > 0 && (
                    <ContentGroup
                      label={t.edit.sections}
                      values={content.sections.map((section) => section.heading)}
                    />
                  )}
                  {content.lists.length > 0 && (
                    <ContentGroup
                      label={t.edit.lists}
                      values={content.lists.map((list) => list.title)}
                    />
                  )}
                  {content.facts.length > 0 && (
                    <ContentGroup
                      label={t.edit.facts}
                      values={content.facts.map((facts) => facts.items[0]?.label || facts.id)}
                    />
                  )}
                  {content.links.length > 0 && (
                    <ContentGroup
                      label={t.edit.links}
                      values={content.links.map((link) => link.label)}
                    />
                  )}
                </div>
              )}
              <div style={{ display: 'flex', gap: 8, marginTop: 14, flexWrap: 'wrap' }}>
                <button onClick={() => router.push('/edit')} style={ghostBtn}>
                  {p.editContent}
                </button>
                <button onClick={() => void rebuild()} disabled={busy} style={ghostBtn}>
                  {p.rebuild}
                </button>
              </div>
            </section>
          </aside>
        </div>

        {error && <ErrorBanner message={error} />}
        {notice && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14 }}>
            {notice}
          </p>
        )}
      </div>
    </Shell>
  );
}

function ContentGroup({ label, values }: { label: string; values: string[] }) {
  return (
    <div>
      <span
        style={{
          fontSize: 11,
          fontWeight: 600,
          letterSpacing: '0.08em',
          textTransform: 'uppercase',
          color: 'var(--text-muted)',
        }}
      >
        {label}
      </span>
      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 6 }}>
        {values.map((value) => (
          <span
            key={value}
            style={{
              fontSize: 12,
              padding: '4px 9px',
              borderRadius: 999,
              background: 'var(--surface-2)',
              border: '1px solid var(--border)',
            }}
          >
            {value}
          </span>
        ))}
      </div>
    </div>
  );
}

const panel = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
} satisfies React.CSSProperties;

const heading = {
  fontSize: 15,
  fontWeight: 700,
  letterSpacing: '-0.01em',
  marginBottom: 10,
} satisfies React.CSSProperties;
