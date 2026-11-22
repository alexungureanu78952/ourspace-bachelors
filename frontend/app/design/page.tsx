'use client';

import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { useRouter } from 'next/navigation';
import {
  createPreview,
  createRevision,
  getBuild,
  getLatestRevision,
  getMyProfile,
  startBuild,
  type BuildJob,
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
      setState({
        profile,
        files: latest?.source.files ?? DEFAULT_SOURCE,
        parentId: latest?.id ?? null,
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
  const { t } = useTranslation();
  const d = t.design;
  const [files, setFiles] = useState<SourceFiles>(initial);
  const [parentId, setParentId] = useState<string | null>(initialParent);
  const [busy, setBusy] = useState(false);
  const [job, setJob] = useState<BuildJob | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [error, setError] = useState('');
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

  const status = job ? d[job.status] : null;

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
        <button onClick={() => void saveAndBuild()} disabled={busy} style={accentBtn}>
          {busy && !job ? d.saving : d.build}
        </button>
        {status && (
          <p role="status" style={{ fontSize: 14, color: 'var(--text-muted)' }}>
            {status}
          </p>
        )}
      </div>

      {error && <ErrorBanner message={error} />}

      {job && job.diagnostics.length > 0 && (
        <section aria-label={d.diagnostics} style={panel}>
          <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 10 }}>{d.diagnostics}</h3>
          <ul style={{ display: 'flex', flexDirection: 'column', gap: 10, paddingLeft: 18 }}>
            {job.diagnostics.map((item, index) => (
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
