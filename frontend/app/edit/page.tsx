'use client';

import { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import {
  getMyProfile,
  getProfileContent,
  rebuildLatest,
  updateProfileContent,
  VersionConflictError,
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
import { useTranslation } from '../../lib/i18n';

export default function EditPage() {
  const auth = useAuth();
  const router = useRouter();
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [loaded, setLoaded] = useState<{ content: ProfileContent; version: number } | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then(async (p) => {
        setProfile(p);
        if (!p) {
          router.replace('/create');
          return;
        }
        const content = await getProfileContent(p.id);
        setLoaded({ content: content.content, version: content.version });
      })
      .catch(() => {
        setFailed(true);
        setProfile(null);
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (failed) return <ErrorBanner message="Could not load your profile." />;
  if (profile === undefined || (profile && !loaded)) return <Spinner />;
  if (profile === null || !loaded) return null;

  return (
    <Shell user={auth.user}>
      <ContentForm
        profileId={profile.id}
        initial={loaded.content}
        initialVersion={loaded.version}
        onCancel={() => router.push('/profile')}
        onViewPage={() => router.push('/profile')}
      />
    </Shell>
  );
}

function id(prefix: string): string {
  return (prefix + '-' + Math.random().toString(36).slice(2, 8)).slice(0, 40);
}

function ContentForm({
  profileId,
  initial,
  initialVersion,
  onCancel,
  onViewPage,
}: {
  profileId: string;
  initial: ProfileContent;
  initialVersion: number;
  onCancel: () => void;
  onViewPage: () => void;
}) {
  const { t } = useTranslation();
  const e = t.edit;
  const [content, setContent] = useState(initial);
  const [version, setVersion] = useState(initialVersion);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const [loading, setLoading] = useState(false);

  const update = <K extends keyof ProfileContent>(key: K, value: ProfileContent[K]): void => {
    setContent((current) => ({ ...current, [key]: value }));
    setSaved(false);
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
    const clean: ProfileContent = {
      ...content,
      displayName: content.displayName.trim(),
      sections: content.sections
        .filter((section) => section.heading.trim())
        .map((section) => ({
          ...section,
          heading: section.heading.trim(),
          body: section.body.trim(),
        })),
      lists: content.lists
        .filter((list) => list.title.trim())
        .map((list) => ({
          ...list,
          title: list.title.trim(),
          items: list.items.map((item) => item.trim()).filter(Boolean),
        })),
      facts: content.facts
        .map((group) => ({
          ...group,
          title: group.title.trim(),
          items: group.items
            .filter((item) => item.label.trim() && item.value.trim())
            .map((item) => ({ label: item.label.trim(), value: item.value.trim() })),
        }))
        .filter((group) => group.title || group.items.length > 0),
    };
    try {
      const result = await updateProfileContent(profileId, version, clean);
      setContent(result.content);
      setVersion(result.version);
      setSaved(true);
    } catch (caught) {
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

  async function rebuildAndView(): Promise<void> {
    setLoading(true);
    setError('');
    try {
      const job = await rebuildLatest(profileId);
      if (!job) {
        setError(t.profile.noRevision);
        return;
      }
      if (job.status !== 'succeeded') {
        setError(job.diagnostics[0]?.message ?? e.fallbackError);
        return;
      }
      onViewPage();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : e.fallbackError);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div>
      <h2 style={{ fontSize: 26, fontWeight: 800, marginBottom: 8 }}>{e.title}</h2>
      <p style={{ color: 'var(--text-muted)', fontSize: 14, marginBottom: 28, lineHeight: 1.5 }}>
        {e.subtitle}
      </p>

      {error && <ErrorBanner message={error} />}
      {saved && !error && (
        <div
          role="status"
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
          <button type="button" onClick={() => void rebuildAndView()} style={ghostBtn}>
            {t.profile.rebuild}
          </button>
        </div>
      )}

      <form
        onSubmit={(event) => void handleSubmit(event)}
        style={{ display: 'flex', flexDirection: 'column', gap: 26 }}
      >
        <fieldset style={fieldset}>
          <div>
            <label htmlFor="content-display-name" style={label}>
              {e.displayName}
            </label>
            <input
              id="content-display-name"
              value={content.displayName}
              onChange={(event) => update('displayName', event.target.value)}
              maxLength={200}
              required
              style={input}
            />
          </div>
          <div style={twoColumns}>
            <div>
              <label htmlFor="content-tagline" style={label}>
                {e.tagline} <span style={optionalStyle}>{e.optional}</span>
              </label>
              <input
                id="content-tagline"
                value={content.tagline}
                onChange={(event) => update('tagline', event.target.value)}
                maxLength={120}
                style={input}
              />
            </div>
            <div>
              <label htmlFor="content-mood" style={label}>
                {e.mood} <span style={optionalStyle}>{e.optional}</span>
              </label>
              <input
                id="content-mood"
                value={content.mood}
                onChange={(event) => update('mood', event.target.value)}
                maxLength={80}
                style={input}
              />
            </div>
          </div>
          <div>
            <label htmlFor="content-bio" style={label}>
              {e.bio} <span style={optionalStyle}>{e.optional}</span>
            </label>
            <textarea
              id="content-bio"
              value={content.bio}
              onChange={(event) => update('bio', event.target.value)}
              maxLength={2000}
              rows={5}
              style={{ ...input, resize: 'vertical', minHeight: 120 }}
            />
          </div>
        </fieldset>

        <fieldset style={fieldset}>
          <legend style={legend}>{e.sections}</legend>
          {content.sections.map((section, index) => (
            <div key={section.id} style={card}>
              <label htmlFor={'section-heading-' + section.id} style={label}>
                {e.sectionHeading}
              </label>
              <input
                id={'section-heading-' + section.id}
                value={section.heading}
                maxLength={120}
                onChange={(event) =>
                  update(
                    'sections',
                    content.sections.map((item, at) =>
                      at === index ? { ...item, heading: event.target.value } : item,
                    ),
                  )
                }
                style={input}
              />
              <label htmlFor={'section-body-' + section.id} style={{ ...label, marginTop: 10 }}>
                {e.sectionBody}
              </label>
              <textarea
                id={'section-body-' + section.id}
                value={section.body}
                maxLength={4000}
                rows={4}
                onChange={(event) =>
                  update(
                    'sections',
                    content.sections.map((item, at) =>
                      at === index ? { ...item, body: event.target.value } : item,
                    ),
                  )
                }
                style={{ ...input, resize: 'vertical' }}
              />
              <button
                type="button"
                onClick={() =>
                  update(
                    'sections',
                    content.sections.filter((_, at) => at !== index),
                  )
                }
                style={removeButton}
              >
                {e.remove}
              </button>
            </div>
          ))}
          <button
            type="button"
            style={ghostBtn}
            disabled={content.sections.length >= 20}
            onClick={() =>
              update('sections', [
                ...content.sections,
                { id: id('section'), heading: '', body: '' },
              ])
            }
          >
            {e.addSection}
          </button>
        </fieldset>

        <fieldset style={fieldset}>
          <legend style={legend}>{e.lists}</legend>
          {content.lists.map((list, index) => (
            <div key={list.id} style={card}>
              <label htmlFor={'list-title-' + list.id} style={label}>
                {e.listTitle}
              </label>
              <input
                id={'list-title-' + list.id}
                value={list.title}
                maxLength={80}
                onChange={(event) =>
                  update(
                    'lists',
                    content.lists.map((item, at) =>
                      at === index ? { ...item, title: event.target.value } : item,
                    ),
                  )
                }
                style={input}
              />
              <label htmlFor={'list-items-' + list.id} style={{ ...label, marginTop: 10 }}>
                {e.listItems}
              </label>
              <textarea
                id={'list-items-' + list.id}
                value={list.items.join('\n')}
                rows={4}
                placeholder={e.listItemsHint}
                onChange={(event) =>
                  update(
                    'lists',
                    content.lists.map((item, at) =>
                      at === index ? { ...item, items: event.target.value.split('\n') } : item,
                    ),
                  )
                }
                style={{ ...input, resize: 'vertical' }}
              />
              <button
                type="button"
                onClick={() =>
                  update(
                    'lists',
                    content.lists.filter((_, at) => at !== index),
                  )
                }
                style={removeButton}
              >
                {e.remove}
              </button>
            </div>
          ))}
          <button
            type="button"
            style={ghostBtn}
            disabled={content.lists.length >= 10}
            onClick={() =>
              update('lists', [...content.lists, { id: id('list'), title: '', items: [] }])
            }
          >
            {e.addList}
          </button>
        </fieldset>

        <fieldset style={fieldset}>
          <legend style={legend}>{e.facts}</legend>
          {content.facts.map((group, groupIndex) => (
            <div key={group.id} style={card}>
              <label htmlFor={'facts-title-' + group.id} style={label}>
                {e.factTitle}
              </label>
              <input
                id={'facts-title-' + group.id}
                value={group.title}
                maxLength={80}
                onChange={(event) =>
                  update(
                    'facts',
                    content.facts.map((item, at) =>
                      at === groupIndex ? { ...item, title: event.target.value } : item,
                    ),
                  )
                }
                style={input}
              />
              {group.items.map((item, itemIndex) => (
                <div key={itemIndex} style={{ ...twoColumns, marginTop: 10 }}>
                  <input
                    aria-label={e.factLabel}
                    value={item.label}
                    maxLength={60}
                    placeholder={e.factLabel}
                    onChange={(event) =>
                      update(
                        'facts',
                        content.facts.map((entry, at) =>
                          at === groupIndex
                            ? {
                                ...entry,
                                items: entry.items.map((fact, factAt) =>
                                  factAt === itemIndex
                                    ? { ...fact, label: event.target.value }
                                    : fact,
                                ),
                              }
                            : entry,
                        ),
                      )
                    }
                    style={input}
                  />
                  <input
                    aria-label={e.factValue}
                    value={item.value}
                    maxLength={200}
                    placeholder={e.factValue}
                    onChange={(event) =>
                      update(
                        'facts',
                        content.facts.map((entry, at) =>
                          at === groupIndex
                            ? {
                                ...entry,
                                items: entry.items.map((fact, factAt) =>
                                  factAt === itemIndex
                                    ? { ...fact, value: event.target.value }
                                    : fact,
                                ),
                              }
                            : entry,
                        ),
                      )
                    }
                    style={input}
                  />
                </div>
              ))}
              <div style={{ display: 'flex', gap: 10, marginTop: 10, flexWrap: 'wrap' }}>
                <button
                  type="button"
                  style={ghostBtn}
                  disabled={group.items.length >= 20}
                  onClick={() =>
                    update(
                      'facts',
                      content.facts.map((entry, at) =>
                        at === groupIndex
                          ? { ...entry, items: [...entry.items, { label: '', value: '' }] }
                          : entry,
                      ),
                    )
                  }
                >
                  {e.addFactItem}
                </button>
                <button
                  type="button"
                  style={removeButton}
                  onClick={() =>
                    update(
                      'facts',
                      content.facts.filter((_, at) => at !== groupIndex),
                    )
                  }
                >
                  {e.remove}
                </button>
              </div>
            </div>
          ))}
          <button
            type="button"
            style={ghostBtn}
            disabled={content.facts.length >= 5}
            onClick={() =>
              update('facts', [
                ...content.facts,
                { id: id('facts'), title: '', items: [{ label: '', value: '' }] },
              ])
            }
          >
            {e.addFact}
          </button>
        </fieldset>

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

const fieldset = {
  border: '1px solid var(--border)',
  borderRadius: 14,
  padding: '18px 20px 20px',
  margin: 0,
  display: 'flex',
  flexDirection: 'column',
  gap: 16,
} satisfies React.CSSProperties;

const legend = {
  fontSize: 13,
  fontWeight: 700,
  letterSpacing: '0.08em',
  textTransform: 'uppercase',
  color: 'var(--text-muted)',
  padding: '0 6px',
} satisfies React.CSSProperties;

const twoColumns = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(14rem, 1fr))',
  gap: 14,
} satisfies React.CSSProperties;

const card = {
  border: '1px solid var(--border)',
  borderRadius: 10,
  padding: '14px 16px',
  display: 'flex',
  flexDirection: 'column',
} satisfies React.CSSProperties;

const optionalStyle = { fontWeight: 400, color: 'var(--text-muted)' } satisfies React.CSSProperties;

const removeButton = {
  ...ghostBtn,
  alignSelf: 'flex-start',
  marginTop: 10,
  color: '#ffb4b4',
} satisfies React.CSSProperties;
