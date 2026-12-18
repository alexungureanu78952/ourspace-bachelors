'use client';

import { useMemo, useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import {
  createDocumentRevision,
  createPreview,
  getBuild,
  getLatestRevision,
  startBuild,
} from '@/shared/api/revisions';
import type { BuildDiagnostic, BuildJob, Profile, ProfileContent } from '@/shared/api/types';
import { cancelGeneration, getGeneration, startGeneration } from '@/shared/generation/api';
import { ACTIVE_RUN, type GenerationMode, type GenerationRun } from '@/shared/generation/types';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import type {
  ProfileComponent,
  ProfileDocument,
  Theme,
} from '../../../runtime/document/src/schema.js';
import {
  TEMPLATES,
  buildTemplateDocument,
  catalogFromContent,
  getTemplate,
} from '../../../runtime/document/src/templates.js';
import { renderProfile } from '../../../runtime/renderer/src/render.js';
import {
  GENERATION_POLL_LIMIT,
  GENERATION_POLL_MS,
  POLL_LIMIT,
  POLL_MS,
  UNIQUE_TYPES,
  compileSafely,
  contrastWarnings,
  createComponent,
  normalizeDocument,
  templateForDocument,
  type ComponentType,
  type EditorTab,
  type Region,
} from './model';
import { heading, panel } from './styles';
import { EditorPreview } from './EditorPreview';
import { StylesPanel } from './StylesPanel';
import { AiPanel } from './AiPanel';
import { ThemePanel } from './ThemePanel';
import { LayoutPanel } from './LayoutPanel';
import { ComponentInspector } from './ComponentInspector';

export function Editor({
  profile,
  content,
  initialDocument,
  initialRevisionId,
  fromTemplate,
}: {
  profile: Profile;
  content: ProfileContent;
  initialDocument: ProfileDocument;
  initialRevisionId: string | null;
  fromTemplate: boolean;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const router = useRouter();
  const [document, setDocument] = useState(initialDocument);
  const [revisionId, setRevisionId] = useState(initialRevisionId);
  const [description, setDescription] = useState('');
  const [run, setRun] = useState<GenerationRun | null>(null);
  const [job, setJob] = useState<BuildJob | null>(null);
  const [busy, setBusy] = useState(false);
  const [mode, setMode] = useState<GenerationMode>('plan');
  const [templateId, setTemplateId] = useState<string | null>(TEMPLATES[0].id);
  const [galleryId, setGalleryId] = useState<string>(
    () => templateForDocument(initialDocument, content) ?? TEMPLATES[0]!.id,
  );
  const [alternatives, setAlternatives] = useState<string[]>([]);
  const [ideaNotice, setIdeaNotice] = useState('');
  const [galleryNotice, setGalleryNotice] = useState('');
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [drag, setDrag] = useState<{ region: Region; index: number } | null>(null);
  const [tab, setTab] = useState<EditorTab>(fromTemplate ? 'styles' : 'layout');
  const [selected, setSelected] = useState<{ region: Region; index: number } | null>(null);
  const cancelled = useRef(false);

  const compiled = useMemo(() => compileSafely(document), [document]);
  const galleryTemplate = getTemplate(galleryId) ?? TEMPLATES[0]!;
  // Selecting a catalog card applies the style immediately, so the main preview is always the real document.
  const shown = compiled;
  const shownTheme = document.theme;

  const warnings = useMemo(() => contrastWarnings(document), [document]);
  const preview = useMemo(
    // The avatar lives on the platform origin, not the content origin used by published artifacts.
    () => (shown.tree ? renderProfile(shown.tree, content, '/bff') : null),
    [shown.tree, content],
  );
  // The artifact paints html/body for a full-bleed page; the editor must not repaint the app shell.
  const previewCss = useMemo(
    () => shown.css.replace(/html,\s*body\s*\{[^{}]*\}\s*/g, ''),
    [shown.css],
  );
  const runActive = run !== null && ACTIVE_RUN.has(run.status);
  const diagnostics: BuildDiagnostic[] = job?.diagnostics ?? [];

  const update = (next: ProfileDocument): void => {
    setDocument(next);
    setSaved(false);
  };

  function changeTheme(patch: Partial<Theme>): void {
    update({ ...document, theme: { ...document.theme, ...patch } });
  }

  function components(region: Region): ProfileComponent[] {
    return region === 'main' ? document.layout.regions.main : (document.layout.regions.aside ?? []);
  }

  function setRegions(main: ProfileComponent[], aside: ProfileComponent[]): void {
    update({
      ...document,
      layout: { ...document.layout, regions: { main, aside } },
    });
  }

  function setComponents(region: Region, list: ProfileComponent[]): void {
    setRegions(
      region === 'main' ? list : document.layout.regions.main,
      region === 'aside' ? list : (document.layout.regions.aside ?? []),
    );
  }

  function patchComponent(region: Region, index: number, patch: Partial<ProfileComponent>): void {
    setComponents(
      region,
      components(region).map((component, at) =>
        at === index ? ({ ...component, ...patch } as ProfileComponent) : component,
      ),
    );
  }

  function move(region: Region, index: number, delta: number, to?: Region): void {
    const list = [...components(region)];
    const [item] = list.splice(index, 1);
    if (!item) return;
    if (to && to !== region) {
      const target = [...components(to), item];
      setRegions(region === 'main' ? list : target, region === 'aside' ? list : target);
      return;
    }
    list.splice(Math.max(0, Math.min(list.length, index + delta)), 0, item);
    setComponents(region, list);
  }

  function add(type: ComponentType): void {
    if (UNIQUE_TYPES.has(type)) {
      const all = [...components('main'), ...components('aside')];
      if (all.some((component) => component.type === type)) return;
    }
    const component = createComponent(type, content);
    const index = components('main').length;
    setComponents('main', [...components('main'), component]);
    setSelected({ region: 'main', index });
    setTab('component');
  }

  async function save(): Promise<void> {
    setBusy(true);
    setError('');
    setSaved(false);
    setJob(null);
    try {
      const revision = await createDocumentRevision(profile.id, document, revisionId);
      setRevisionId(revision.id);
      const build = await startBuild(profile.id, revision.id);
      setJob(build);
      let current = build;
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
      if (current.status === 'failed' || current.status === 'rejected') setSaved(false);
      else setSaved(true);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : e.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function generate(): Promise<void> {
    setBusy(true);
    setError('');
    setJob(null);
    setAlternatives([]);
    setIdeaNotice('');
    try {
      let current = await startGeneration(
        profile.id,
        description,
        revisionId,
        mode,
        mode === 'theme' ? templateId : null,
      );
      setRun(current);
      for (let i = 0; i < GENERATION_POLL_LIMIT && ACTIVE_RUN.has(current.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, GENERATION_POLL_MS));
        if (cancelled.current) return;
        current = await getGeneration(current.id);
        setRun(current);
      }
      if (current.currentRevisionId) {
        const latest = await getLatestRevision(profile.id);
        const json = latest?.source.files['profile.json'];
        if (json) {
          const updated = normalizeDocument(JSON.parse(json), content);
          setDocument(updated);
          setGalleryId(templateForDocument(updated, content) ?? galleryId);
          setRevisionId(latest?.id ?? null);
        }
      }
      if (current.alternatives.length > 1) setAlternatives(current.alternatives);
      if (current.status === 'succeeded' && current.resultArtifactId) {
        const session = await createPreview(current.resultArtifactId);
        setPreviewUrl(session.url);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : e.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  function chooseIdea(json: string): void {
    try {
      const updated = normalizeDocument(JSON.parse(json), content);
      setDocument(updated);
      setGalleryId(templateForDocument(updated, content) ?? galleryId);
      setIdeaNotice(t.generation.ideaApplied);
      setSaved(false);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : e.fallbackError);
    }
  }

  async function stop(): Promise<void> {
    if (!run) return;
    try {
      setRun(await cancelGeneration(run.id));
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : e.fallbackError);
    }
  }

  function selectTemplate(id: string): void {
    const template = getTemplate(id);
    if (!template) return;
    setGalleryId(id);
    setGalleryNotice(t.generation.templateApplied);
    update(buildTemplateDocument(template, catalogFromContent(content), template.defaultTheme));
  }

  function removeComponent(region: Region, index: number): void {
    setComponents(
      region,
      components(region).filter((_, at) => at !== index),
    );
    if (selected?.region === region && selected.index === index) setSelected(null);
  }

  const tabs: { id: EditorTab; label: string }[] = [
    { id: 'styles', label: e.tabs.styles },
    { id: 'layout', label: e.tabs.layout },
    ...(selected ? [{ id: 'component' as const, label: e.tabs.component }] : []),
    { id: 'theme', label: e.tabs.theme },
    { id: 'ai', label: e.tabs.ai },
  ];

  function changeMode(next: GenerationMode): void {
    setMode(next);
    if (next === 'repair' && description.trim().length === 0)
      setDescription(
        'Improve the current page and fix the build problems without changing the overall design.',
      );
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'flex-start',
          gap: 12,
          flexWrap: 'wrap',
        }}
      >
        <div>
          <h2 style={{ fontSize: 24, fontWeight: 800 }}>{e.title}</h2>
          <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4, maxWidth: 640 }}>
            {e.subtitle}
          </p>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          <button onClick={() => router.push('/profile')} style={ghostBtn}>
            {e.back}
          </button>
          <button onClick={() => router.push('/design')} style={ghostBtn}>
            {e.designCode}
          </button>
        </div>
      </div>

      <div className="os-editor-grid">
        <EditorPreview
          tab={tab}
          galleryTemplateName={galleryTemplate.name}
          shown={shown}
          preview={preview}
          previewCss={previewCss}
          shownTheme={shownTheme}
          previewUrl={previewUrl}
        />

        <section aria-label={e.tabsLabel} style={panel}>
          <div
            role="tablist"
            aria-label={e.tabsLabel}
            style={{ display: 'flex', gap: 6, marginBottom: 16, flexWrap: 'wrap' }}
          >
            {tabs.map((item) => (
              <button
                key={item.id}
                role="tab"
                aria-selected={tab === item.id}
                onClick={() => setTab(item.id)}
                style={{
                  ...ghostBtn,
                  fontWeight: tab === item.id ? 700 : 400,
                  color: tab === item.id ? 'var(--text)' : 'var(--text-muted)',
                  borderColor: tab === item.id ? 'var(--accent)' : 'var(--border)',
                  background: tab === item.id ? 'var(--accent-soft)' : 'transparent',
                }}
              >
                {item.label}
              </button>
            ))}
          </div>

          {tab === 'styles' && (
            <StylesPanel
              galleryId={galleryId}
              onSelect={selectTemplate}
              galleryNotice={galleryNotice}
            />
          )}

          {tab === 'ai' && (
            <AiPanel
              mode={mode}
              revisionId={revisionId}
              onModeChange={changeMode}
              templateId={templateId}
              onTemplateIdChange={setTemplateId}
              description={description}
              onDescriptionChange={setDescription}
              busy={busy}
              runActive={runActive}
              run={run}
              onGenerate={() => void generate()}
              onStop={() => void stop()}
              alternatives={alternatives}
              content={content}
              onChoose={chooseIdea}
              ideaNotice={ideaNotice}
            />
          )}

          {tab === 'theme' && (
            <ThemePanel document={document} update={update} changeTheme={changeTheme} />
          )}

          {tab === 'layout' && (
            <LayoutPanel
              document={document}
              content={content}
              selected={selected}
              drag={drag}
              setDrag={setDrag}
              onSelect={(region, index) => {
                setSelected({ region, index });
                setTab('component');
              }}
              onAdd={add}
              onMove={move}
              onRemove={removeComponent}
            />
          )}

          {tab === 'component' && (
            <ComponentInspector
              document={document}
              content={content}
              selected={selected}
              onPatch={(patch) => {
                if (!selected) return;
                patchComponent(selected.region, selected.index, patch);
              }}
              onRemove={() => {
                if (selected) removeComponent(selected.region, selected.index);
              }}
            />
          )}

          {warnings.length > 0 && (
            <div style={{ marginTop: 16 }}>
              <h3 style={heading}>{e.contrast}</h3>
              <ul style={{ paddingLeft: 18, fontSize: 13 }}>
                {warnings.map((item) => (
                  <li key={item}>{item}</li>
                ))}
              </ul>
            </div>
          )}
        </section>
      </div>

      {error && <ErrorBanner message={error} />}
      {diagnostics.length > 0 && (
        <section aria-label={e.diagnostics} style={panel}>
          <h3 style={heading}>{e.diagnostics}</h3>
          <ul style={{ paddingLeft: 18, fontSize: 13 }}>
            {diagnostics.map((item, index) => (
              <li key={index}>
                <code style={{ fontSize: 12 }}>{item.path}</code> — {item.message}
              </li>
            ))}
          </ul>
        </section>
      )}

      <div
        style={{
          position: 'sticky',
          bottom: 0,
          zIndex: 10,
          display: 'flex',
          gap: 12,
          alignItems: 'center',
          flexWrap: 'wrap',
          padding: '12px 0',
          background: 'var(--bg)',
          borderTop: '1px solid var(--border)',
        }}
      >
        <button onClick={() => void save()} disabled={busy} style={accentBtn}>
          {busy ? e.saving : e.save}
        </button>
        <span aria-live="polite" style={{ fontSize: 13, color: 'var(--text-muted)' }}>
          {saved ? e.saved : job ? e.buildStatuses[job.status] : ''}
        </span>
        {saved && (
          <button onClick={() => router.push('/profile')} style={ghostBtn}>
            {e.viewProfile}
          </button>
        )}
      </div>
    </div>
  );
}
