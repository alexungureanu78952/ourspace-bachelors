'use client';

import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { useRouter } from 'next/navigation';
import {
  cancelGeneration,
  createPreview,
  createRevision,
  getBuild,
  getGeneration,
  getLatestRevision,
  getMyProfile,
  getRevision,
  startBuild,
  startGeneration,
  type BuildDiagnostic,
  type BuildJob,
  type GenerationRun,
  type Profile,
  type SourceFiles,
} from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  accentBtn,
  ghostBtn,
  label,
} from '../../components/shared';
import { useTranslation } from '../../lib/i18n';

// Starting point for a profile without revisions; mirrors the runtime-v1 fixture.
const DEFAULT_SOURCE: SourceFiles = {
  'Profile.tsx': `export default function Profile({ data }) {
  return (
    <main className="profile">
      <h1>{data.displayName}</h1>
      <p>{data.bio}</p>
      {data.sections}
    </main>
  );
}
`,
  'styles.css': `.profile {
  color: #eeeeff;
  background: #19152d;
  padding: 32px;
  font-family: sans-serif;
}
h1 {
  font-size: 40px;
}
`,
};

const POLL_MS = 1000;
const POLL_LIMIT = 90;
// A run makes up to a few model calls, each followed by a build; allow several minutes.
const GENERATION_POLL_MS = 1500;
const GENERATION_POLL_LIMIT = 400;
const ACTIVE_RUN = new Set<GenerationRun['status']>(['queued', 'generating', 'building']);

export default function DesignPage() {
  const auth = useAuth();
  const router = useRouter();
  const [state, setState] = useState<
    { profile: Profile; files: SourceFiles; parentId: string | null } | null | undefined
  >(undefined);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    (async () => {
      const profile = await getMyProfile();
      if (!profile) {
        router.replace('/create');
        return;
      }
      const latest = await getLatestRevision(profile.id);
      const codeRevision = latest?.source.files['Profile.tsx'] !== undefined;
      setState({
        profile,
        files: codeRevision ? (latest!.source.files as SourceFiles) : DEFAULT_SOURCE,
        parentId: codeRevision ? latest!.id : null,
      });
    })().catch(() => {
      setState(null);
      router.replace('/');
    });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (!state) return <Spinner />;

  return (
    <Shell user={auth.user}>
      <Designer
        profile={state.profile}
        initial={state.files}
        initialParent={state.parentId}
        onBack={() => router.push('/profile')}
      />
    </Shell>
  );
}

function Designer({
  profile,
  initial,
  initialParent,
  onBack,
}: {
  profile: Profile;
  initial: SourceFiles;
  initialParent: string | null;
  onBack: () => void;
}) {
  const router = useRouter();
  const { t } = useTranslation();
  const d = t.design;
  const [files, setFiles] = useState<SourceFiles>(initial);
  const [parentId, setParentId] = useState<string | null>(initialParent);
  const [busy, setBusy] = useState(false);
  const [job, setJob] = useState<BuildJob | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [description, setDescription] = useState('');
  const [fromCurrent, setFromCurrent] = useState(initialParent !== null);
  const [run, setRun] = useState<GenerationRun | null>(null);
  const cancelled = useRef(false);

  useEffect(
    () => () => {
      cancelled.current = true;
    },
    [],
  );

  async function saveAndBuild() {
    setBusy(true);
    setError('');
    try {
      const revision = await createRevision(profile.id, files, parentId);
      setParentId(revision.id);
      let current = await startBuild(profile.id, revision.id);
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
        const session = await createPreview(current.artifactId);
        setPreviewUrl(session.url);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : d.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function generate() {
    setBusy(true);
    setError('');
    setJob(null);
    try {
      let current = await startGeneration(profile.id, description, fromCurrent ? parentId : null);
      setRun(current);
      for (let i = 0; i < GENERATION_POLL_LIMIT && ACTIVE_RUN.has(current.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, GENERATION_POLL_MS));
        if (cancelled.current) return;
        current = await getGeneration(current.id);
        setRun(current);
      }
      // Success and budget exhaustion both leave a candidate worth showing; the creator can keep editing it.
      if (
        current.currentRevisionId &&
        (current.status === 'succeeded' || current.status === 'exhausted')
      ) {
        const revision = await getRevision(profile.id, current.currentRevisionId);
        if (revision.source.files['profile.json']) {
          // The generator targets documents by default; the visual editor owns that format.
          router.push('/editor');
          return;
        }
        setFiles(revision.source.files as SourceFiles);
        setParentId(revision.id);
      }
      if (current.status === 'succeeded' && current.resultArtifactId) {
        const session = await createPreview(current.resultArtifactId);
        setPreviewUrl(session.url);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : d.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function stopGeneration() {
    if (!run) return;
    try {
      setRun(await cancelGeneration(run.id));
    } catch (err) {
      setError(err instanceof Error ? err.message : d.fallbackError);
    }
  }

  const status = job ? d[job.status] : null;
  const runActive = run !== null && ACTIVE_RUN.has(run.status);
  const diagnostics: BuildDiagnostic[] = run && !job ? run.diagnostics : (job?.diagnostics ?? []);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
        <div>
          <h2 style={{ fontSize: 26, fontWeight: 800 }}>{d.title}</h2>
          <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4, maxWidth: 560 }}>
            {d.subtitle}
          </p>
        </div>
        <button onClick={onBack} style={ghostBtn}>
          {d.back}
        </button>
      </div>

      <section aria-label={d.ai.title} style={panel}>
        <h3 style={{ fontSize: 15, fontWeight: 700 }}>{d.ai.title}</h3>
        <p style={{ color: 'var(--text-muted)', fontSize: 13, margin: '4px 0 10px' }}>
          {d.ai.hint}
        </p>
        <label htmlFor="ai-description" style={label}>
          {d.ai.title}
        </label>
        <textarea
          id="ai-description"
          value={description}
          rows={3}
          maxLength={2000}
          placeholder={d.ai.placeholder}
          onChange={(event) => setDescription(event.target.value)}
          style={{ ...code, fontFamily: 'inherit', marginTop: 6 }}
        />
        <div
          style={{
            display: 'flex',
            alignItems: 'center',
            gap: 14,
            flexWrap: 'wrap',
            marginTop: 10,
          }}
        >
          <button
            onClick={() => void generate()}
            disabled={busy || description.trim().length === 0}
            style={accentBtn}
          >
            {d.ai.generate}
          </button>
          {runActive && (
            <button onClick={() => void stopGeneration()} style={ghostBtn}>
              {d.ai.cancel}
            </button>
          )}
          {parentId && (
            <label style={{ fontSize: 13, display: 'flex', gap: 6, alignItems: 'center' }}>
              <input
                type="checkbox"
                checked={fromCurrent}
                onChange={(event) => setFromCurrent(event.target.checked)}
              />
              {d.ai.fromCurrent}
            </label>
          )}
        </div>
        {run && !job && (
          <p role="status" style={{ fontSize: 14, color: 'var(--text-muted)', marginTop: 10 }}>
            {runActive &&
              run.modelCalls > 0 &&
              `${d.ai.attempt} ${run.modelCalls}/${run.maxModelCalls} · `}
            {d.ai[run.status]}
          </p>
        )}
      </section>

      <SourceEditor
        id="profile-tsx"
        title={d.source}
        value={files['Profile.tsx']}
        rows={12}
        onChange={(value) => setFiles({ ...files, 'Profile.tsx': value })}
      />
      <SourceEditor
        id="styles-css"
        title={d.styles}
        value={files['styles.css']}
        rows={10}
        onChange={(value) => setFiles({ ...files, 'styles.css': value })}
      />

      <div style={{ display: 'flex', alignItems: 'center', gap: 14, flexWrap: 'wrap' }}>
        <button
          onClick={() => {
            setRun(null);
            void saveAndBuild();
          }}
          disabled={busy}
          style={accentBtn}
        >
          {busy && !job ? d.saving : d.build}
        </button>
        {status && (
          <p role="status" style={{ fontSize: 14, color: 'var(--text-muted)' }}>
            {status}
          </p>
        )}
        {job?.status === 'succeeded' && (
          <button onClick={() => router.push('/profile')} style={ghostBtn}>
            {t.editor.viewProfile}
          </button>
        )}
      </div>

      {error && <ErrorBanner message={error} />}

      {diagnostics.length > 0 && (
        <section aria-label={d.diagnostics} style={panel}>
          <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 10 }}>{d.diagnostics}</h3>
          <ul style={{ display: 'flex', flexDirection: 'column', gap: 10, paddingLeft: 18 }}>
            {diagnostics.map((item, index) => (
              <li key={index} style={{ fontSize: 14, lineHeight: 1.5 }}>
                <code style={{ fontSize: 12 }}>{item.path}</code> — {item.message}
                {item.recommendation && (
                  <span style={{ display: 'block', color: 'var(--text-muted)' }}>
                    {item.recommendation}
                  </span>
                )}
              </li>
            ))}
          </ul>
        </section>
      )}

      <section aria-label={d.preview} style={{ ...panel, padding: 0, overflow: 'hidden' }}>
        {previewUrl ? (
          // The preview origin carries no session; the artifact's own CSP adds the sandbox.
          <iframe
            key={previewUrl}
            src={previewUrl}
            sandbox="allow-scripts"
            title={d.preview}
            style={{ width: '100%', height: 480, border: 'none', display: 'block' }}
          />
        ) : (
          <p style={{ padding: 24, color: 'var(--text-muted)', fontSize: 14 }}>{d.previewEmpty}</p>
        )}
      </section>
    </div>
  );
}

function SourceEditor({
  id,
  title,
  value,
  rows,
  onChange,
}: {
  id: string;
  title: string;
  value: string;
  rows: number;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
      <label htmlFor={id} style={label}>
        {title}
      </label>
      <textarea
        id={id}
        value={value}
        rows={rows}
        spellCheck={false}
        onChange={(event) => onChange(event.target.value)}
        style={code}
      />
    </div>
  );
}

const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 14,
  padding: '18px 22px',
};

const code: CSSProperties = {
  width: '100%',
  fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Consolas, monospace',
  fontSize: 13,
  lineHeight: 1.55,
  padding: 14,
  background: 'var(--surface)',
  color: 'var(--text)',
  border: '1px solid var(--border)',
  borderRadius: 10,
  resize: 'vertical',
  tabSize: 2,
};
