'use client';

import { useEffect, useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import {
  createDocumentRevision,
  createPreview,
  createRevision,
  getBuild,
  getLatestRevision,
  startBuild,
} from '@/shared/api/revisions';
import { getMyProfile } from '@/shared/api/profiles';
import type { BuildJob, Profile, Revision, SourceFiles } from '@/shared/api/types';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { POLL_LIMIT, POLL_MS, parseDocument, pretty, type Authoring } from './model';
import { DesignSourceSection } from './DesignSourceSection';
import { DesignDiagnostics } from './DesignDiagnostics';
import { DesignPreview } from './DesignPreview';
import { RevisionDetailsSection } from './RevisionDetailsSection';
import { panel } from './styles';

export default function DesignPage() {
  const auth = useAuth();
  const router = useRouter();
  const { t } = useTranslation();
  const d = t.design;
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [revision, setRevision] = useState<Revision | null>(null);
  const [authoring, setAuthoring] = useState<Authoring>('document');
  const [documentText, setDocumentText] = useState('');
  const [files, setFiles] = useState<SourceFiles>({ 'Profile.tsx': '', 'styles.css': '' });
  const [busy, setBusy] = useState(false);
  const [job, setJob] = useState<BuildJob | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [copied, setCopied] = useState('');
  const cancelled = useRef(false);

  useEffect(
    () => () => {
      cancelled.current = true;
    },
    [],
  );

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    (async () => {
      const loaded = await getMyProfile();
      if (!loaded) {
        router.replace('/create');
        return;
      }
      setProfile(loaded);
      applyRevision(await getLatestRevision(loaded.id));
    })().catch((caught) => {
      setError(caught instanceof Error ? caught.message : d.fallbackError);
      setProfile(null);
    });
  }, [auth.kind, router, d.fallbackError]);

  function applyRevision(latest: Revision | null): void {
    setRevision(latest);
    const document = latest?.source.files['profile.json'];
    if (document !== undefined) {
      setAuthoring('document');
      setDocumentText(pretty('profile.json', document));
    } else {
      setAuthoring('code');
      setFiles({
        'Profile.tsx': latest?.source.files['Profile.tsx'] ?? '',
        'styles.css': latest?.source.files['styles.css'] ?? '',
      });
    }
  }

  async function reload(): Promise<void> {
    if (!profile) return;
    setError('');
    setNotice('');
    applyRevision(await getLatestRevision(profile.id));
  }

  async function saveAndBuild(): Promise<void> {
    if (!profile) return;
    setBusy(true);
    setError('');
    setNotice('');
    setJob(null);
    setPreviewUrl(null);
    try {
      let next: Revision;
      if (authoring === 'document') {
        const parsed = parseDocument(documentText, d.invalidJson, d.invalidDocument);
        if (!parsed.success) {
          setError(parsed.error);
          return;
        }
        next = await createDocumentRevision(profile.id, parsed.value, revision?.id ?? null);
      } else {
        next = await createRevision(profile.id, files, revision?.id ?? null);
      }

      setRevision(next);
      let current = await startBuild(profile.id, next.id);
      setJob(current);
      for (
        let i = 0;
        i < POLL_LIMIT && (current.status === 'queued' || current.status === 'running');
        i++
      ) {
        await new Promise((resolve) => setTimeout(resolve, POLL_MS));
        if (cancelled.current) return;
        current = await getBuild(current.id);
        setJob(current);
      }

      if (current.status === 'succeeded' && current.artifactId) {
        setPreviewUrl((await createPreview(current.artifactId)).url);
        setNotice(d.succeeded);
        applyRevision(await getLatestRevision(profile.id));
      } else if (current.status !== 'queued' && current.status !== 'running') {
        setError(current.diagnostics[0]?.message ?? d.failed);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : d.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function copy(name: string, value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(name);
      window.setTimeout(() => setCopied(''), 1500);
    } catch {
      setCopied('');
    }
  }

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined) return <Spinner />;
  if (profile === null) return <ErrorBanner message={error || d.fallbackError} />;

  const validation =
    authoring === 'document' ? parseDocument(documentText, d.invalidJson, d.invalidDocument) : null;
  const status = job ? d[job.status] : null;
  const diagnostics = job?.diagnostics ?? [];

  return (
    <Shell user={auth.user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
          <div>
            <h2 style={{ fontSize: 26, fontWeight: 800 }}>{d.title}</h2>
            <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4, maxWidth: 720 }}>
              {d.privateNote}
            </p>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button onClick={() => router.push('/editor')} style={accentBtn}>
              {d.openEditor}
            </button>
            <button onClick={() => router.push('/profile')} style={ghostBtn}>
              {d.back}
            </button>
          </div>
        </div>

        {!revision ? (
          <section style={panel}>
            <p style={{ color: 'var(--text-muted)', fontSize: 14 }}>{d.empty}</p>
          </section>
        ) : (
          <>
            <DesignSourceSection
              authoring={authoring}
              documentText={documentText}
              onDocumentTextChange={setDocumentText}
              validation={validation}
              files={files}
              onFileChange={(name, value) => setFiles({ ...files, [name]: value })}
              onReload={() => void reload()}
              busy={busy}
              onSaveAndBuild={() => void saveAndBuild()}
              status={status}
            />

            {error && <ErrorBanner message={error} />}
            <DesignDiagnostics diagnostics={diagnostics} />
            <DesignPreview previewUrl={previewUrl} />
            <RevisionDetailsSection
              revision={revision}
              authoring={authoring}
              documentText={documentText}
              files={files}
              copied={copied}
              onCopy={(name, value) => void copy(name, value)}
            />
          </>
        )}

        {notice && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14 }}>
            {notice}
          </p>
        )}
      </div>
    </Shell>
  );
}
