'use client';

import { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import {
  assetUrl,
  getAvatarJob,
  getMyProfile,
  getProfileContent,
  rebuildLatest,
  updateProfileContent,
  uploadAvatar,
  VersionConflictError,
  type AvatarJob,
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
        onOpenEditor={() => router.push('/editor')}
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
      facts: (() => {
        const items = content.facts
          .flatMap((group) => group.items)
          .filter((item) => item.label.trim() && item.value.trim())
          .map((item) => ({ label: item.label.trim(), value: item.value.trim() }));
        return items.length > 0 ? [{ id: content.facts[0]?.id ?? 'facts', title: '', items }] : [];
      })(),
      links: content.links
        .filter((link) => link.label.trim() && link.url.trim())
        .map((link) => ({
          ...link,
          label: link.label.trim(),
          url: link.url.trim(),
        })),
      avatar:
        content.avatar && content.avatar.alt.trim()
          ? { ...content.avatar, alt: content.avatar.alt.trim() }
          : null,
    };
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

  const factsId = content.facts[0]?.id ?? 'facts';
  const factItems = content.facts.flatMap((group) => group.items);
  const setFactItems = (items: ProfileContent['facts'][number]['items']): void =>
    update('facts', items.length > 0 ? [{ id: factsId, title: '', items }] : []);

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
          <legend style={legend}>{e.avatar}</legend>
          <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>
            {e.avatarHint}
          </p>
          {content.avatar && (
            <img
              src={assetUrl(content.avatar.assetId)}
              alt={content.avatar.alt}
              style={{
                width: 96,
                height: 96,
                objectFit: 'cover',
                borderRadius: 16,
                border: '1px solid var(--border)',
                marginBottom: 10,
              }}
            />
          )}
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
            <label style={{ ...ghostBtn, display: 'inline-flex', cursor: 'pointer' }}>
              {avatarBusy ? e.avatarProcessing : e.uploadAvatar}
              <input
                type="file"
                accept="image/jpeg,image/png,image/webp"
                disabled={avatarBusy}
                style={{ display: 'none' }}
                onChange={(event) => {
                  const file = event.target.files?.[0];
                  event.target.value = '';
                  if (file) void uploadPicture(file);
                }}
              />
            </label>
            {content.avatar && (
              <button
                type="button"
                style={ghostBtn}
                disabled={avatarBusy}
                onClick={() => update('avatar', null)}
              >
                {e.removeAvatar}
              </button>
            )}
          </div>
          {content.avatar && (
            <div style={{ marginTop: 10 }}>
              <label htmlFor="avatar-alt" style={label}>
                {e.avatarAlt}
              </label>
              <input
                id="avatar-alt"
                value={content.avatar.alt}
                maxLength={200}
                onChange={(event) =>
                  update('avatar', { ...content.avatar!, alt: event.target.value })
                }
                style={input}
              />
            </div>
          )}
          {avatarError && (
            <p style={{ color: 'var(--error-text)', fontSize: 13, marginTop: 8 }}>{avatarError}</p>
          )}
          <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 8 }}>
            {e.avatarSaveHint}
          </p>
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
          <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{e.factsHint}</p>
          {factItems.map((item, index) => (
            <div key={index} style={card}>
              <div style={twoColumns}>
                <div>
                  <label htmlFor={'fact-label-' + String(index)} style={label}>
                    {e.factLabel}
                  </label>
                  <input
                    id={'fact-label-' + String(index)}
                    value={item.label}
                    maxLength={60}
                    onChange={(event) =>
                      setFactItems(
                        factItems.map((fact, at) =>
                          at === index ? { ...fact, label: event.target.value } : fact,
                        ),
                      )
                    }
                    style={input}
                  />
                </div>
                <div>
                  <label htmlFor={'fact-value-' + String(index)} style={label}>
                    {e.factValue}
                  </label>
                  <input
                    id={'fact-value-' + String(index)}
                    value={item.value}
                    maxLength={200}
                    onChange={(event) =>
                      setFactItems(
                        factItems.map((fact, at) =>
                          at === index ? { ...fact, value: event.target.value } : fact,
                        ),
                      )
                    }
                    style={input}
                  />
                </div>
              </div>
              <button
                type="button"
                style={removeButton}
                onClick={() => setFactItems(factItems.filter((_, at) => at !== index))}
              >
                {e.remove}
              </button>
            </div>
          ))}
          <button
            type="button"
            style={ghostBtn}
            disabled={factItems.length >= 20}
            onClick={() => setFactItems([...factItems, { label: '', value: '' }])}
          >
            {e.addFactItem}
          </button>
        </fieldset>

        <fieldset style={fieldset}>
          <legend style={legend}>{e.links}</legend>
          <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{e.linksHint}</p>
          {content.links.map((link, index) => (
            <div key={link.id} style={card}>
              <div style={twoColumns}>
                <div>
                  <label htmlFor={'link-label-' + link.id} style={label}>
                    {e.linkLabel}
                  </label>
                  <input
                    id={'link-label-' + link.id}
                    value={link.label}
                    maxLength={80}
                    onChange={(event) =>
                      update(
                        'links',
                        content.links.map((item, at) =>
                          at === index ? { ...item, label: event.target.value } : item,
                        ),
                      )
                    }
                    style={input}
                  />
                </div>
                <div>
                  <label htmlFor={'link-url-' + link.id} style={label}>
                    {e.linkUrl}
                  </label>
                  <input
                    id={'link-url-' + link.id}
                    type="url"
                    inputMode="url"
                    value={link.url}
                    maxLength={2048}
                    placeholder="https://example.com"
                    onChange={(event) =>
                      update(
                        'links',
                        content.links.map((item, at) =>
                          at === index ? { ...item, url: event.target.value } : item,
                        ),
                      )
                    }
                    style={input}
                  />
                </div>
              </div>
              <button
                type="button"
                style={removeButton}
                onClick={() =>
                  update(
                    'links',
                    content.links.filter((_, at) => at !== index),
                  )
                }
              >
                {e.remove}
              </button>
            </div>
          ))}
          <button
            type="button"
            style={ghostBtn}
            disabled={content.links.length >= 20}
            onClick={() =>
              update('links', [...content.links, { id: id('link'), label: '', url: '' }])
            }
          >
            {e.addLink}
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
  borderRadius: 'var(--radius-card)',
  background: 'var(--surface)',
  padding: '20px 22px 22px',
  margin: 0,
  display: 'flex',
  flexDirection: 'column',
  gap: 16,
  boxShadow: 'var(--shadow-soft)',
} satisfies React.CSSProperties;

const legend = {
  fontSize: 12,
  fontWeight: 700,
  letterSpacing: '0.1em',
  textTransform: 'uppercase',
  color: 'var(--secondary)',
  padding: '0 8px',
} satisfies React.CSSProperties;

const twoColumns = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(14rem, 1fr))',
  gap: 14,
} satisfies React.CSSProperties;

const card = {
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  background: 'var(--surface-2)',
  padding: '14px 16px',
  display: 'flex',
  flexDirection: 'column',
} satisfies React.CSSProperties;

const optionalStyle = { fontWeight: 400, color: 'var(--text-muted)' } satisfies React.CSSProperties;

const removeButton = {
  ...ghostBtn,
  alignSelf: 'flex-start',
  marginTop: 10,
  color: 'var(--error-text)',
} satisfies React.CSSProperties;
