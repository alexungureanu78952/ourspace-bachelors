'use client';

import { useEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { useRouter } from 'next/navigation';
import {
  cancelGeneration,
  createDocumentRevision,
  createPreview,
  getBuild,
  getGeneration,
  getLatestRevision,
  getMyProfile,
  getProfileContent,
  startBuild,
  startGeneration,
  type BuildDiagnostic,
  type BuildJob,
  type GenerationMode,
  type GenerationRun,
  type Profile,
  type ProfileContent,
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
import { GenerationModePicker } from '../../components/generation';
import { StyleGallery } from '../../components/style-gallery';
import { IdeaComparison } from '../../components/idea-comparison';
import { useTranslation } from '../../lib/i18n';
import {
  BACKGROUND_KINDS,
  BACKGROUND_PATTERNS,
  FONT_CATALOG,
  FONT_IDS,
  PATTERN_SCALES,
  SOCIAL_SLOTS,
  type BackgroundPattern,
  type FontId,
  type PatternScale,
} from '../../../runtime/document/src/catalog.js';
import { compileDocument } from '../../../runtime/document/src/compile.js';
import { contrastRatio } from '../../../runtime/document/src/contrast.js';
import { documentSchema } from '../../../runtime/document/src/schema.js';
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

const POLL_MS = 1000;
const POLL_LIMIT = 120;
const GENERATION_POLL_MS = 1500;
const GENERATION_POLL_LIMIT = 400;
const ACTIVE_RUN = new Set<GenerationRun['status']>(['queued', 'generating', 'building']);

const COMPONENT_TYPES = [
  'header',
  'about',
  'section',
  'sections',
  'list',
  'facts',
  'links',
  'divider',
] as const;
const UNIQUE_TYPES = new Set<(typeof COMPONENT_TYPES)[number]>([
  'header',
  'about',
  'sections',
  'facts',
]);

type EditorTab = 'styles' | 'layout' | 'component' | 'theme' | 'ai';

function compileSafely(document: ProfileDocument): {
  tree: ReturnType<typeof compileDocument>['tree'] | null;
  css: string;
  error: string;
} {
  try {
    return { ...compileDocument(document), error: '' };
  } catch (caught) {
    return {
      tree: null,
      css: '',
      error: caught instanceof Error ? caught.message : 'Invalid document.',
    };
  }
}

function stableJson(value: unknown): string {
  if (Array.isArray(value)) return '[' + value.map(stableJson).join(',') + ']';
  if (value !== null && typeof value === 'object') {
    const record = value as Record<string, unknown>;
    return (
      '{' +
      Object.keys(record)
        .sort()
        .map((key) => JSON.stringify(key) + ':' + stableJson(record[key]))
        .join(',') +
      '}'
    );
  }
  return JSON.stringify(value) ?? 'null';
}

function templateForDocument(
  document: ProfileDocument,
  content: ProfileContent,
): string | undefined {
  const catalog = catalogFromContent(content);
  const target = stableJson(document);
  return TEMPLATES.find(
    (template) =>
      stableJson(buildTemplateDocument(template, catalog, template.defaultTheme)) === target,
  )?.id;
}

function defaultDocument(content: ProfileContent): ProfileDocument {
  const main: ProfileComponent[] = [
    {
      type: 'header',
      id: 'header',
      showTagline: true,
      showMood: true,
      avatar: content.avatar ? 'circle' : 'none',
    },
    { type: 'about', id: 'about', heading: 'About', style: { surface: 'card' } },
  ];
  for (const section of content.sections)
    main.push({
      type: 'section',
      id: 'sec-' + section.id,
      contentId: section.id,
      variant: 'plain',
    });
  for (const list of content.lists)
    main.push({ type: 'list', id: 'list-' + list.id, contentId: list.id, presentation: 'chips' });
  for (const facts of content.facts)
    main.push({
      type: 'facts',
      id: 'facts-' + facts.id,
      contentId: facts.id,
      presentation: 'rows',
    });
  if (content.links.length > 0) main.push({ type: 'links', id: 'links', presentation: 'buttons' });
  return {
    schemaVersion: 'profile-document-v1',
    theme: {
      palette: {
        background: '#101322',
        surface: '#1c2138',
        text: '#f2f4ff',
        mutedText: '#b6bdd6',
        accent: '#5ad1a5',
        accentText: '#062216',
        border: '#38405e',
      },
      background: { kind: 'solid' },
      typography: {
        headingFont: 'serif-modern',
        bodyFont: 'system-sans',
        scale: 'normal',
        headingWeight: 700,
        headingCase: 'normal',
        letterSpacing: 'normal',
      },
      shape: { radius: 12, borderWidth: 1, borderStyle: 'solid' },
      spacing: 'normal',
      shadow: 'soft',
      hover: 'lift',
    },
    layout: { kind: 'single', regions: { main }, socialSlots: [] },
  };
}

function normalizeDocument(value: unknown, content: ProfileContent): ProfileDocument {
  const parsed = documentSchema.safeParse(value);
  if (!parsed.success) return defaultDocument(content);
  // Older or AI-produced documents may repeat a component that is unique by design. Keep the first.
  const seen = new Set<string>();
  const unique = (components: ProfileComponent[]): ProfileComponent[] =>
    components.filter((component) => {
      if (!UNIQUE_TYPES.has(component.type)) return true;
      if (seen.has(component.type)) return false;
      seen.add(component.type);
      return true;
    });
  return {
    ...parsed.data,
    layout: {
      ...parsed.data.layout,
      regions: {
        main: unique(parsed.data.layout.regions.main),
        ...(parsed.data.layout.regions.aside
          ? { aside: unique(parsed.data.layout.regions.aside) }
          : {}),
      },
    },
  };
}

export default function EditorPage() {
  const auth = useAuth();
  const router = useRouter();
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [content, setContent] = useState<ProfileContent | null>(null);
  const [document, setDocument] = useState<ProfileDocument | null>(null);
  const [revisionId, setRevisionId] = useState<string | null>(null);
  const [fromTemplate, setFromTemplate] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then(async (p) => {
        setProfile(p);
        if (!p) {
          router.replace('/create');
          return;
        }
        const [loadedContent, latest] = await Promise.all([
          getProfileContent(p.id),
          getLatestRevision(p.id),
        ]);
        setContent(loadedContent.content);
        const json = latest?.source.files['profile.json'];
        if (latest?.source.manifest.schemaVersion === 'profile-source-v2' && json) {
          try {
            setDocument(normalizeDocument(JSON.parse(json), loadedContent.content));
            setRevisionId(latest.id);
            setFromTemplate(false);
            return;
          } catch {
            // Fall through to a template.
          }
        }
        setDocument(defaultDocument(loadedContent.content));
        setFromTemplate(true);
      })
      .catch((caught) => {
        setProfile(null);
        setError(caught instanceof Error ? caught.message : 'Could not load the editor.');
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined || (profile && (!content || !document))) return <Spinner />;
  if (profile === null || !content || !document)
    return <ErrorBanner message={error || 'Could not load the editor.'} />;

  return (
    <Shell user={auth.user} wide>
      <Editor
        profile={profile}
        content={content}
        initialDocument={document}
        initialRevisionId={revisionId}
        fromTemplate={fromTemplate}
      />
    </Shell>
  );
}

function Editor({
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

  function add(type: (typeof COMPONENT_TYPES)[number]): void {
    if (UNIQUE_TYPES.has(type)) {
      const all = [...components('main'), ...components('aside')];
      if (all.some((component) => component.type === type)) return;
    }
    const base = { id: newId(type), style: {} } as const;
    let component: ProfileComponent;
    switch (type) {
      case 'header':
        component = { ...base, type, showTagline: true, showMood: true, avatar: 'none' };
        break;
      case 'about':
        component = { ...base, type, heading: 'About' };
        break;
      case 'sections':
        component = { ...base, type, variant: 'plain', columns: '1' };
        break;
      case 'divider':
        component = { ...base, type, divider: 'line' };
        break;
      case 'section':
        component = {
          ...base,
          type,
          contentId: content.sections[0]?.id ?? '',
          variant: 'plain',
        };
        break;
      case 'list':
        component = {
          ...base,
          type,
          contentId: content.lists[0]?.id ?? '',
          presentation: 'bullets',
        };
        break;
      case 'facts':
        component = {
          ...base,
          type,
          contentId: content.facts[0]?.id ?? '',
          presentation: 'rows',
        };
        break;
      case 'links':
        component = { ...base, type, presentation: 'buttons' };
        break;
    }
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

  const patternBackground =
    document.theme.background.kind === 'pattern' ? document.theme.background : null;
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
        <section aria-label={e.preview} style={{ ...panel, minWidth: 0 }}>
          <div
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              gap: 8,
              flexWrap: 'wrap',
              marginBottom: 10,
            }}
          >
            <h3 style={{ ...heading, marginBottom: 0 }}>
              {tab === 'styles' ? t.generation.preview : e.preview}
            </h3>
            {tab === 'styles' && (
              <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>
                {galleryTemplate.name}
              </span>
            )}
          </div>
          {tab === 'styles' && <p style={{ ...hint, marginTop: -4 }}>{e.stylePreviewNote}</p>}
          {shown.error && <ErrorBanner message={shown.error} />}
          {!shown.error && shown.tree && (
            <>
              <style>{previewCss}</style>
              <div
                style={{
                  background: shownTheme.palette.background,
                  borderRadius: 10,
                  overflow: 'hidden',
                }}
              >
                {preview ?? <p style={{ padding: 16 }}>{e.previewEmpty}</p>}
              </div>
            </>
          )}
          {previewUrl && (
            <p style={{ marginTop: 10, fontSize: 12 }}>
              <a href={previewUrl} target="_blank" rel="noreferrer">
                {e.openBuiltPage}
              </a>
            </p>
          )}
        </section>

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
            <>
              <h3 style={heading}>{t.generation.templates}</h3>
              <StyleGallery selectedId={galleryId} onSelect={selectTemplate} />
              {galleryNotice && (
                <p
                  role="status"
                  style={{ fontSize: 13, color: 'var(--text-muted)', marginTop: 10 }}
                >
                  {galleryNotice}
                </p>
              )}
            </>
          )}

          {tab === 'ai' && (
            <>
              <h3 style={heading}>{t.design.ai.title}</h3>
              <p style={hint}>{t.design.ai.hint}</p>
              <GenerationModePicker
                mode={mode}
                canRepair={Boolean(revisionId)}
                onChange={changeMode}
              />
              {mode === 'theme' && (
                <div style={{ marginTop: 10 }}>
                  <label htmlFor="editor-theme-style" style={{ ...label, marginBottom: 4 }}>
                    {t.generation.baseStyle}
                  </label>
                  <select
                    id="editor-theme-style"
                    value={templateId ?? TEMPLATES[0].id}
                    onChange={(event) => setTemplateId(event.target.value)}
                    style={{ ...input, width: '100%' }}
                  >
                    {TEMPLATES.map((template) => (
                      <option key={template.id} value={template.id}>
                        {template.name} · {template.era}
                      </option>
                    ))}
                  </select>
                </div>
              )}
              <textarea
                aria-label={t.design.ai.title}
                value={description}
                onChange={(event) => setDescription(event.target.value)}
                rows={3}
                maxLength={2000}
                placeholder={t.design.ai.placeholder}
                style={{ ...input, resize: 'vertical', marginTop: 12 }}
              />
              <div style={{ display: 'flex', gap: 10, marginTop: 8, flexWrap: 'wrap' }}>
                <button
                  onClick={() => void generate()}
                  disabled={busy || description.trim().length === 0}
                  style={accentBtn}
                >
                  {t.design.ai.generate}
                </button>
                {runActive && (
                  <button onClick={() => void stop()} style={ghostBtn}>
                    {t.design.ai.cancel}
                  </button>
                )}
                {run && (
                  <span style={{ fontSize: 13, color: 'var(--text-muted)', alignSelf: 'center' }}>
                    {t.design.ai[run.status]}
                  </span>
                )}
              </div>
              {alternatives.length > 1 && (
                <div
                  style={{
                    marginTop: 18,
                    paddingTop: 16,
                    borderTop: '1px solid var(--border)',
                  }}
                >
                  <IdeaComparison
                    alternatives={alternatives}
                    content={content}
                    busy={busy}
                    onChoose={chooseIdea}
                  />
                  {ideaNotice && (
                    <p
                      role="status"
                      style={{ fontSize: 13, color: 'var(--text-muted)', marginTop: 8 }}
                    >
                      {ideaNotice}
                    </p>
                  )}
                </div>
              )}
            </>
          )}

          {tab === 'theme' && (
            <>
              <h3 style={heading}>{e.theme}</h3>
              <p style={hint}>{e.liveHint}</p>
              <label style={label}>{e.layout}</label>
              <select
                aria-label={e.layout}
                value={document.layout.kind}
                onChange={(event) => {
                  const kind = event.target.value as ProfileDocument['layout']['kind'];
                  const aside = document.layout.regions.aside ?? [];
                  update({
                    ...document,
                    layout: {
                      ...document.layout,
                      kind,
                      regions:
                        kind === 'single'
                          ? { main: [...document.layout.regions.main, ...aside] }
                          : { main: document.layout.regions.main, aside },
                    },
                  });
                }}
                style={input}
              >
                {(['single', 'two-column', 'sidebar-left', 'sidebar-right'] as const).map(
                  (kind) => (
                    <option key={kind} value={kind}>
                      {e.layouts[kind]}
                    </option>
                  ),
                )}
              </select>

              <label style={{ ...label, marginTop: 12 }}>{e.palette}</label>
              {(Object.keys(document.theme.palette) as (keyof Theme['palette'])[]).map((key) => (
                <div
                  key={key}
                  style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}
                >
                  <input
                    aria-label={`${e.palette}: ${e.paletteLabels[key]}`}
                    type="color"
                    value={document.theme.palette[key]}
                    onChange={(event) =>
                      changeTheme({
                        palette: { ...document.theme.palette, [key]: event.target.value },
                      })
                    }
                    style={{ width: 34, height: 28, border: 0, background: 'none' }}
                  />
                  <span style={{ fontSize: 12 }}>{e.paletteLabels[key]}</span>
                </div>
              ))}

              <label style={{ ...label, marginTop: 12 }}>{e.backgroundKind}</label>
              <select
                aria-label={e.backgroundKind}
                value={document.theme.background.kind}
                onChange={(event) => {
                  const kind = event.target.value as Theme['background']['kind'];
                  changeTheme({
                    background:
                      kind === 'solid'
                        ? { kind: 'solid' }
                        : kind === 'linear'
                          ? {
                              kind: 'linear',
                              angle: 135,
                              stops: [
                                { color: document.theme.palette.background, at: 0 },
                                { color: document.theme.palette.surface, at: 100 },
                              ],
                            }
                          : kind === 'radial'
                            ? {
                                kind: 'radial',
                                stops: [
                                  { color: document.theme.palette.background, at: 0 },
                                  { color: document.theme.palette.surface, at: 100 },
                                ],
                              }
                            : {
                                kind: 'pattern',
                                pattern: 'dots',
                                ink: document.theme.palette.accent,
                                scale: 'medium',
                              },
                  });
                }}
                style={input}
              >
                {BACKGROUND_KINDS.map((kind) => (
                  <option key={kind} value={kind}>
                    {e.backgroundKinds[kind]}
                  </option>
                ))}
              </select>
              {patternBackground && (
                <div style={{ ...two, marginTop: 8 }}>
                  <div>
                    <label style={label}>{e.pattern}</label>
                    <select
                      aria-label={e.pattern}
                      value={patternBackground.pattern}
                      onChange={(event) =>
                        changeTheme({
                          background: {
                            ...patternBackground,
                            pattern: event.target.value as BackgroundPattern,
                          },
                        })
                      }
                      style={{ ...input, width: '100%' }}
                    >
                      {BACKGROUND_PATTERNS.map((pattern) => (
                        <option key={pattern} value={pattern}>
                          {e.patterns[pattern]}
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label style={label}>{e.patternInk}</label>
                    <input
                      aria-label={e.patternInk}
                      type="color"
                      value={patternBackground.ink}
                      onChange={(event) =>
                        changeTheme({
                          background: {
                            ...patternBackground,
                            ink: event.target.value,
                          },
                        })
                      }
                      style={{
                        width: 48,
                        height: 34,
                        border: '1px solid var(--border)',
                        borderRadius: 6,
                        background: 'none',
                      }}
                    />
                  </div>
                  <div>
                    <label style={label}>{e.patternScale}</label>
                    <select
                      aria-label={e.patternScale}
                      value={patternBackground.scale}
                      onChange={(event) =>
                        changeTheme({
                          background: {
                            ...patternBackground,
                            scale: event.target.value as PatternScale,
                          },
                        })
                      }
                      style={{ ...input, width: '100%' }}
                    >
                      {PATTERN_SCALES.map((scale) => (
                        <option key={scale} value={scale}>
                          {e.patternScales[scale]}
                        </option>
                      ))}
                    </select>
                  </div>
                </div>
              )}
              {document.theme.background.kind !== 'solid' &&
                document.theme.background.kind !== 'pattern' && (
                  <div style={{ display: 'flex', gap: 8, alignItems: 'center', marginTop: 8 }}>
                    {document.theme.background.kind === 'linear' && (
                      <>
                        <span style={{ fontSize: 12 }}>{e.angle}</span>
                        <input
                          type="number"
                          min={0}
                          max={359}
                          value={document.theme.background.angle}
                          onChange={(event) =>
                            changeTheme({
                              background: {
                                kind: 'linear',
                                angle: Number(event.target.value),
                                stops:
                                  document.theme.background.kind === 'linear'
                                    ? document.theme.background.stops
                                    : [],
                              },
                            })
                          }
                          style={{ ...input, width: 80 }}
                        />
                      </>
                    )}
                    {document.theme.background.stops.map((stop, index) => (
                      <div key={index} style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
                        <input
                          aria-label={`${e.stops} ${index + 1}`}
                          type="color"
                          value={stop.color}
                          onChange={(event) => {
                            const background = document.theme.background;
                            if (background.kind !== 'linear' && background.kind !== 'radial')
                              return;
                            changeTheme({
                              background: {
                                ...background,
                                stops: background.stops.map((item, at) =>
                                  at === index ? { ...item, color: event.target.value } : item,
                                ),
                              },
                            });
                          }}
                          style={{ width: 30, height: 26, border: 0, background: 'none' }}
                        />
                        <input
                          type="number"
                          min={0}
                          max={100}
                          value={stop.at}
                          onChange={(event) => {
                            const background = document.theme.background;
                            if (background.kind !== 'linear' && background.kind !== 'radial')
                              return;
                            changeTheme({
                              background: {
                                ...background,
                                stops: background.stops.map((item, at) =>
                                  at === index ? { ...item, at: Number(event.target.value) } : item,
                                ),
                              },
                            });
                          }}
                          style={{ ...input, width: 64 }}
                        />
                      </div>
                    ))}
                  </div>
                )}

              <div style={two}>
                <Choice
                  label={e.headingFont}
                  value={document.theme.typography.headingFont}
                  options={FONT_IDS}
                  optionLabel={(option) => FONT_CATALOG[option as FontId].name}
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        headingFont: value as Theme['typography']['headingFont'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.bodyFont}
                  value={document.theme.typography.bodyFont}
                  options={FONT_IDS}
                  optionLabel={(option) => FONT_CATALOG[option as FontId].name}
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        bodyFont: value as Theme['typography']['bodyFont'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.scale}
                  value={document.theme.typography.scale}
                  options={['compact', 'normal', 'large']}
                  optionLabel={(option) => e.scales[option as keyof typeof e.scales]}
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        scale: value as Theme['typography']['scale'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.headingWeight}
                  value={String(document.theme.typography.headingWeight)}
                  options={['400', '600', '700', '800']}
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        headingWeight: Number(value) as Theme['typography']['headingWeight'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.headingCase}
                  value={document.theme.typography.headingCase}
                  options={['normal', 'uppercase']}
                  optionLabel={(option) => e.headingCases[option as keyof typeof e.headingCases]}
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        headingCase: value as Theme['typography']['headingCase'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.letterSpacing}
                  value={document.theme.typography.letterSpacing}
                  options={['tight', 'normal', 'wide']}
                  optionLabel={(option) =>
                    e.letterSpacings[option as keyof typeof e.letterSpacings]
                  }
                  onChange={(value) =>
                    changeTheme({
                      typography: {
                        ...document.theme.typography,
                        letterSpacing: value as Theme['typography']['letterSpacing'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.spacing}
                  value={document.theme.spacing}
                  options={['compact', 'normal', 'relaxed']}
                  optionLabel={(option) => e.spacings[option as keyof typeof e.spacings]}
                  onChange={(value) => changeTheme({ spacing: value as Theme['spacing'] })}
                />
                <Choice
                  label={e.shadow}
                  value={document.theme.shadow}
                  options={['none', 'soft', 'strong']}
                  optionLabel={(option) => e.shadows[option as keyof typeof e.shadows]}
                  onChange={(value) => changeTheme({ shadow: value as Theme['shadow'] })}
                />
                <Choice
                  label={e.hover}
                  value={document.theme.hover}
                  options={['none', 'lift', 'accent']}
                  optionLabel={(option) => e.hovers[option as keyof typeof e.hovers]}
                  onChange={(value) => changeTheme({ hover: value as Theme['hover'] })}
                />
                <Choice
                  label={e.radius}
                  value={String(document.theme.shape.radius)}
                  options={['0', '4', '8', '12', '16', '24']}
                  onChange={(value) =>
                    changeTheme({
                      shape: {
                        ...document.theme.shape,
                        radius: Number(value) as Theme['shape']['radius'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.borderWidth}
                  value={String(document.theme.shape.borderWidth)}
                  options={['0', '1', '2', '4']}
                  onChange={(value) =>
                    changeTheme({
                      shape: {
                        ...document.theme.shape,
                        borderWidth: Number(value) as Theme['shape']['borderWidth'],
                      },
                    })
                  }
                />
                <Choice
                  label={e.borderStyle}
                  value={document.theme.shape.borderStyle}
                  options={['solid', 'dashed', 'dotted', 'double']}
                  optionLabel={(option) => e.borderStyles[option as keyof typeof e.borderStyles]}
                  onChange={(value) =>
                    changeTheme({
                      shape: {
                        ...document.theme.shape,
                        borderStyle: value as Theme['shape']['borderStyle'],
                      },
                    })
                  }
                />
              </div>
            </>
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

type Region = 'main' | 'aside';

function componentSummary(component: ProfileComponent, content: ProfileContent): string {
  switch (component.type) {
    case 'header':
      return content.displayName;
    case 'about':
      return component.heading || content.bio.slice(0, 48) || 'Bio';
    case 'section':
      return (
        content.sections.find((item) => item.id === component.contentId)?.heading ??
        component.contentId
      );
    case 'sections':
      return `${content.sections.length} section${content.sections.length === 1 ? '' : 's'}`;
    case 'list':
      return (
        content.lists.find((item) => item.id === component.contentId)?.title ?? component.contentId
      );
    case 'facts': {
      const facts = content.facts.find((item) => item.id === component.contentId);
      return facts?.items[0]?.label ?? facts?.id ?? component.contentId;
    }
    case 'links':
      return `${content.links.length} link${content.links.length === 1 ? '' : 's'}`;
    case 'divider':
      return component.divider;
  }
}

function LayoutPanel({
  document,
  content,
  selected,
  drag,
  setDrag,
  onSelect,
  onAdd,
  onMove,
  onRemove,
}: {
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  drag: { region: Region; index: number } | null;
  setDrag: (value: { region: Region; index: number } | null) => void;
  onSelect: (region: Region, index: number) => void;
  onAdd: (type: (typeof COMPONENT_TYPES)[number]) => void;
  onMove: (region: Region, index: number, delta: number, to?: Region) => void;
  onRemove: (region: Region, index: number) => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const all = [...document.layout.regions.main, ...(document.layout.regions.aside ?? [])];
  return (
    <div>
      <p style={hint}>{e.layoutHint}</p>
      <h3 style={heading}>{e.addComponent}</h3>
      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginBottom: 16 }}>
        {COMPONENT_TYPES.map((type) => (
          <button
            key={type}
            style={tiny}
            onClick={() => onAdd(type)}
            disabled={
              (UNIQUE_TYPES.has(type) && all.some((c) => c.type === type)) ||
              (type === 'section' && content.sections.length === 0) ||
              (type === 'sections' && content.sections.length === 0) ||
              (type === 'list' && content.lists.length === 0) ||
              (type === 'facts' && content.facts.length === 0) ||
              (type === 'links' && content.links.length === 0)
            }
          >
            + {e.componentTypes[type]}
          </button>
        ))}
      </div>
      <RegionList
        region="main"
        document={document}
        content={content}
        selected={selected}
        drag={drag}
        setDrag={setDrag}
        onSelect={onSelect}
        onMove={onMove}
        onRemove={onRemove}
        showAside={document.layout.kind !== 'single'}
      />
      {document.layout.kind !== 'single' && (
        <RegionList
          region="aside"
          document={document}
          content={content}
          selected={selected}
          drag={drag}
          setDrag={setDrag}
          onSelect={onSelect}
          onMove={onMove}
          onRemove={onRemove}
          showAside
        />
      )}
      <div
        style={{
          marginTop: 18,
          paddingTop: 14,
          borderTop: '1px solid var(--border)',
        }}
      >
        <h4 style={{ fontSize: 13, fontWeight: 700, marginBottom: 4 }}>{e.socialWidgets}</h4>
        <p style={hint}>{e.socialWidgetsHint}</p>
        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
          {SOCIAL_SLOTS.map((slot) => (
            <span key={slot} style={socialSlot}>
              {e.socialSlotNames[slot]}
            </span>
          ))}
        </div>
      </div>
    </div>
  );
}

function RegionList({
  region,
  document,
  content,
  selected,
  drag,
  setDrag,
  onSelect,
  onMove,
  onRemove,
  showAside,
}: {
  region: Region;
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  drag: { region: Region; index: number } | null;
  setDrag: (value: { region: Region; index: number } | null) => void;
  onSelect: (region: Region, index: number) => void;
  onMove: (region: Region, index: number, delta: number, to?: Region) => void;
  onRemove: (region: Region, index: number) => void;
  showAside: boolean;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const list =
    region === 'main' ? document.layout.regions.main : (document.layout.regions.aside ?? []);
  return (
    <section aria-label={region === 'main' ? e.main : e.aside} style={{ marginTop: 14 }}>
      <h4 style={{ fontSize: 13, fontWeight: 700, marginBottom: 8 }}>
        {region === 'main' ? e.main : e.aside}
      </h4>
      {list.length === 0 && <p style={{ color: 'var(--text-muted)', fontSize: 13 }}>{e.empty}</p>}
      <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
        {list.map((component, index) => {
          const isSelected = selected?.region === region && selected.index === index;
          return (
            <div
              key={component.id}
              draggable
              onDragStart={() => setDrag({ region, index })}
              onDragOver={(event) => event.preventDefault()}
              onDrop={() => {
                if (drag && drag.region === region && drag.index !== index)
                  onMove(region, drag.index, index - drag.index);
                setDrag(null);
              }}
              style={{
                ...card,
                borderColor: isSelected ? 'var(--accent)' : 'var(--border)',
                boxShadow: isSelected ? '0 0 0 1px var(--accent)' : 'none',
              }}
            >
              <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                <button
                  type="button"
                  onClick={() => onSelect(region, index)}
                  style={{
                    flex: 1,
                    minWidth: 0,
                    textAlign: 'left',
                    background: 'none',
                    border: 0,
                    color: 'var(--text)',
                    cursor: 'pointer',
                  }}
                >
                  <strong style={{ fontSize: 13 }}>{e.componentTypes[component.type]}</strong>
                  <span
                    style={{
                      display: 'block',
                      color: 'var(--text-muted)',
                      fontSize: 12,
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                      whiteSpace: 'nowrap',
                    }}
                  >
                    {componentSummary(component, content)}
                  </span>
                </button>
                <button
                  style={tiny}
                  aria-label={e.moveUp}
                  onClick={() => onMove(region, index, -1)}
                >
                  ↑
                </button>
                <button
                  style={tiny}
                  aria-label={e.moveDown}
                  onClick={() => onMove(region, index, 1)}
                >
                  ↓
                </button>
                {showAside && (
                  <button
                    style={tiny}
                    aria-label={region === 'main' ? e.toAside : e.toMain}
                    onClick={() => onMove(region, index, 0, region === 'main' ? 'aside' : 'main')}
                  >
                    {region === 'main' ? '→' : '←'}
                  </button>
                )}
                <button
                  style={{ ...tiny, color: 'var(--error-text)' }}
                  aria-label={e.remove}
                  onClick={() => onRemove(region, index)}
                >
                  ×
                </button>
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}

function ComponentInspector({
  document,
  content,
  selected,
  onPatch,
  onRemove,
}: {
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  onPatch: (patch: Partial<ProfileComponent>) => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  if (!selected) return <p style={hint}>{e.selectComponent}</p>;
  const list =
    selected.region === 'main'
      ? document.layout.regions.main
      : (document.layout.regions.aside ?? []);
  const component = list[selected.index];
  if (!component) return <p style={hint}>{e.selectComponent}</p>;
  return (
    <div>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 8,
          marginBottom: 10,
        }}
      >
        <h3 style={{ ...heading, marginBottom: 0 }}>
          {e.editComponent}: {e.componentTypes[component.type]}
        </h3>
        <button style={{ ...tiny, color: 'var(--error-text)' }} onClick={onRemove}>
          {e.remove}
        </button>
      </div>

      <div style={two}>
        <Choice
          label={e.surface}
          value={component.style?.surface ?? 'plain'}
          options={['plain', 'card', 'outlined', 'accent']}
          optionLabel={(option) => e.surfaces[option as keyof typeof e.surfaces]}
          onChange={(value) => onPatch({ style: { ...component.style, surface: value as never } })}
        />
        <Choice
          label={e.align}
          value={component.style?.align ?? 'start'}
          options={['start', 'center', 'end']}
          optionLabel={(option) => e.aligns[option as keyof typeof e.aligns]}
          onChange={(value) => onPatch({ style: { ...component.style, align: value as never } })}
        />
        <Choice
          label={e.width}
          value={component.style?.width ?? 'normal'}
          options={['narrow', 'normal', 'wide']}
          optionLabel={(option) => e.widths[option as keyof typeof e.widths]}
          onChange={(value) => onPatch({ style: { ...component.style, width: value as never } })}
        />
      </div>

      {(component.type === 'about' || component.type === 'links') && (
        <Field
          label={e.heading}
          value={component.heading ?? ''}
          onChange={(value) => onPatch({ heading: value })}
        />
      )}
      {component.type === 'header' && (
        <>
          <div style={{ display: 'flex', gap: 14, flexWrap: 'wrap', fontSize: 13, marginTop: 10 }}>
            <label>
              <input
                type="checkbox"
                checked={component.showTagline}
                onChange={(event) => onPatch({ showTagline: event.target.checked })}
              />{' '}
              {e.showTagline}
            </label>
            <label>
              <input
                type="checkbox"
                checked={component.showMood}
                onChange={(event) => onPatch({ showMood: event.target.checked })}
              />{' '}
              {e.showMood}
            </label>
          </div>
          <Choice
            label={e.avatar}
            value={component.avatar}
            options={['none', 'circle', 'rounded', 'square']}
            optionLabel={(option) => e.avatars[option as keyof typeof e.avatars]}
            onChange={(value) => onPatch({ avatar: value as never })}
          />
        </>
      )}
      {'contentId' in component && (
        <ContentChoice
          label={e.contentItem}
          type={
            component.type === 'section' ? 'section' : component.type === 'list' ? 'list' : 'facts'
          }
          value={component.contentId}
          content={content}
          onChange={(value) => onPatch({ contentId: value })}
        />
      )}
      {component.type === 'section' && (
        <Choice
          label={e.variant}
          value={component.variant}
          options={['plain', 'quote', 'highlight']}
          optionLabel={(option) => e.variants[option as keyof typeof e.variants]}
          onChange={(value) => onPatch({ variant: value as never })}
        />
      )}
      {component.type === 'sections' && (
        <>
          <Choice
            label={e.variant}
            value={component.variant}
            options={['plain', 'quote', 'highlight']}
            optionLabel={(option) => e.variants[option as keyof typeof e.variants]}
            onChange={(value) => onPatch({ variant: value as never })}
          />
          <Choice
            label={e.columns}
            value={component.columns}
            options={['1', 'auto']}
            optionLabel={(option) => e.columnOptions[option as keyof typeof e.columnOptions]}
            onChange={(value) => onPatch({ columns: value as never })}
          />
        </>
      )}
      {component.type === 'list' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['bullets', 'numbered', 'chips']}
          optionLabel={(option) => e.listPresentations[option as keyof typeof e.listPresentations]}
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'facts' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['rows', 'grid']}
          optionLabel={(option) =>
            e.factsPresentations[option as keyof typeof e.factsPresentations]
          }
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'links' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['buttons', 'list']}
          optionLabel={(option) =>
            e.linksPresentations[option as keyof typeof e.linksPresentations]
          }
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'divider' && (
        <Choice
          label={e.divider}
          value={component.divider}
          options={['line', 'space', 'dots']}
          optionLabel={(option) => e.dividers[option as keyof typeof e.dividers]}
          onChange={(value) => onPatch({ divider: value as never })}
        />
      )}
    </div>
  );
}

function Choice({
  label: text,
  value,
  options,
  optionLabel,
  onChange,
}: {
  label: string;
  value: string;
  options: readonly string[];
  optionLabel?: (option: string) => string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ minWidth: 0 }}>
      <label style={label}>{text}</label>
      <select
        aria-label={text}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        style={{ ...input, width: '100%' }}
      >
        {options.map((option) => (
          <option key={option} value={option}>
            {optionLabel ? optionLabel(option) : option}
          </option>
        ))}
      </select>
    </div>
  );
}

function Field({
  label: text,
  value,
  onChange,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ marginTop: 8 }}>
      <label style={label}>{text}</label>
      <input
        aria-label={text}
        value={value}
        maxLength={80}
        onChange={(event) => onChange(event.target.value)}
        style={input}
      />
    </div>
  );
}

function ContentChoice({
  label: text,
  type,
  value,
  content,
  onChange,
}: {
  label: string;
  type: 'section' | 'list' | 'facts';
  value: string;
  content: ProfileContent;
  onChange: (value: string) => void;
}) {
  const items =
    type === 'section' ? content.sections : type === 'list' ? content.lists : content.facts;
  return (
    <div style={{ marginTop: 8 }}>
      <label style={label}>{text}</label>
      <select
        aria-label={text}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        style={{ ...input, width: '100%' }}
      >
        {items.map((item) => (
          <option key={item.id} value={item.id}>
            {type === 'facts'
              ? ((item as ProfileContent['facts'][number]).items[0]?.label ?? item.id)
              : item.id}
          </option>
        ))}
      </select>
    </div>
  );
}

function contrastWarnings(document: ProfileDocument): string[] {
  const { palette, background } = document.theme;
  const warnings: string[] = [];
  const check = (foreground: string, color: string, text: string): void => {
    const ratio = contrastRatio(foreground, color);
    if (ratio < 4.5) warnings.push(`${text}: ${ratio.toFixed(2)}:1`);
  };
  check(palette.text, palette.surface, 'Text on surface');
  check(palette.mutedText, palette.surface, 'Muted text on surface');
  check(palette.accentText, palette.accent, 'Accent text on accent');
  if (background.kind === 'solid' || background.kind === 'pattern')
    check(palette.text, palette.background, 'Text on background');
  else
    for (const stop of background.stops) check(palette.text, stop.color, 'Text on background stop');
  return warnings;
}

function newId(prefix: string): string {
  return (prefix + '-' + Math.random().toString(36).slice(2, 8)).slice(0, 40);
}

const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
};
const heading: CSSProperties = {
  fontSize: 15,
  fontWeight: 700,
  letterSpacing: '-0.01em',
  marginBottom: 10,
};
const hint: CSSProperties = {
  color: 'var(--text-muted)',
  fontSize: 12,
  lineHeight: 1.5,
  marginBottom: 12,
};
const two: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(9rem, 1fr))',
  gap: 10,
  marginTop: 8,
};
const card: CSSProperties = {
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  background: 'var(--surface-2)',
  padding: '12px 14px',
  display: 'flex',
  flexDirection: 'column',
  gap: 6,
  cursor: 'grab',
};
const tiny: CSSProperties = { ...ghostBtn, padding: '3px 8px', fontSize: 11 };
const socialSlot: CSSProperties = {
  fontSize: 12,
  padding: '4px 9px',
  borderRadius: 999,
  border: '1px dashed var(--border)',
  color: 'var(--text-muted)',
  background: 'var(--surface-2)',
};
