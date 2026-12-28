'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { useAuth, Shell } from '@/features/account';
import { assetUrl } from '@/shared/api/assets';
import { getMyProfile, getProfileContent } from '@/shared/api/profiles';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { Spinner } from '@/shared/components/Spinner';
import { useTranslation } from '@/shared/i18n';
import {
  createPost,
  deleteMedia,
  deletePost,
  getMedia,
  getMyPosts,
  mediaUrl,
  updatePost,
  uploadMedia,
  type MediaKind,
  type MediaVariantSummary,
  type PostAttachment,
  type PostAudience,
  type PostItem,
} from './api';

type ComposerAttachment = {
  mediaId: string;
  kind: MediaKind;
  status: 'queued' | 'processing' | 'ready' | 'failed';
  variants: MediaVariantSummary[];
  alt: string;
};

type AccountSummary = {
  displayName: string;
  handle: string;
  avatarAssetId: string | null;
};

const ACCEPTED_MEDIA = new Set([
  'image/jpeg',
  'image/png',
  'image/webp',
  'audio/mpeg',
  'audio/ogg',
  'audio/mp4',
  'audio/x-m4a',
  'audio/aac',
  'video/mp4',
  'video/webm',
]);

function fileKind(file: File): MediaKind | null {
  if (!ACCEPTED_MEDIA.has(file.type)) return null;
  if (file.type.startsWith('image/')) return 'image';
  if (file.type.startsWith('audio/')) return 'audio';
  return 'video';
}

function newIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && 'randomUUID' in crypto) return crypto.randomUUID();
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

function UserAvatar({
  name,
  avatarAssetId,
  size = 40,
}: {
  name: string;
  avatarAssetId: string | null;
  size?: number;
}) {
  const initial = name.trim().charAt(0).toUpperCase() || '?';
  const style = {
    width: size,
    height: size,
    borderRadius: '50%',
    flex: '0 0 auto',
    border: '1px solid var(--border)',
  };
  if (avatarAssetId) {
    return <img src={assetUrl(avatarAssetId)} alt="" style={{ ...style, objectFit: 'cover' }} />;
  }
  return (
    <span
      aria-hidden="true"
      className="os-avatar"
      style={{ ...style, width: size, height: size, fontSize: Math.round(size * 0.38) }}
    >
      {initial}
    </span>
  );
}

function PostMediaGallery({ attachments }: { attachments: PostAttachment[] }) {
  const images = attachments.filter((attachment) => attachment.kind === 'image');
  const others = attachments.filter((attachment) => attachment.kind !== 'image');
  if (attachments.length === 0) return null;
  return (
    <div className="os-post-media">
      {images.length > 0 && (
        <div className={`os-post-media-grid${images.length === 1 ? ' single' : ''}`}>
          {images.map((image) => (
            <img
              key={image.mediaId}
              className="os-post-media-img"
              src={mediaUrl(image.mediaId, 'full')}
              alt={image.alt ?? ''}
              loading="lazy"
            />
          ))}
        </div>
      )}
      {others.map((attachment) => {
        if (attachment.kind === 'audio') {
          return (
            <audio
              key={attachment.mediaId}
              className="os-post-audio"
              controls
              preload="metadata"
              src={mediaUrl(attachment.mediaId, 'audio')}
            />
          );
        }
        const hasPoster = attachment.variants.some((variant) => variant.name === 'poster');
        return (
          <video
            key={attachment.mediaId}
            className="os-post-video"
            controls
            preload="metadata"
            src={mediaUrl(attachment.mediaId, 'video')}
            {...(hasPoster ? { poster: mediaUrl(attachment.mediaId, 'poster') } : {})}
          />
        );
      })}
    </div>
  );
}

async function waitForMedia(mediaId: string, failureMessage: string) {
  for (let attempt = 0; attempt < 150; attempt++) {
    const media = await getMedia(mediaId);
    if (media.status === 'ready') return media;
    if (media.status === 'failed') throw new Error(media.failureReason ?? failureMessage);
    await new Promise((resolve) => window.setTimeout(resolve, 1000));
  }
  throw new Error(failureMessage);
}

export default function PostsPage() {
  const auth = useAuth();
  const { t, locale } = useTranslation();
  const p = t.posts;
  const [account, setAccount] = useState<AccountSummary | null>(null);
  const [items, setItems] = useState<PostItem[]>([]);
  const [nextCursor, setNextCursor] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [mediaBusy, setMediaBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [title, setTitle] = useState('');
  const [body, setBody] = useState('');
  const [audience, setAudience] = useState<PostAudience>('public');
  const [attachments, setAttachments] = useState<ComposerAttachment[]>([]);
  const [editing, setEditing] = useState<PostItem | null>(null);
  const [deleteId, setDeleteId] = useState<string | null>(null);
  const [idempotencyKey, setIdempotencyKey] = useState(newIdempotencyKey);

  const displayName =
    account?.displayName ?? (auth.kind === 'ready' ? (auth.user.name ?? p.you) : p.you);
  const handle = account?.handle ?? null;
  const avatarAssetId = account?.avatarAssetId ?? null;

  const load = useCallback(async (cursor?: string) => {
    const page = await getMyPosts(cursor);
    if (cursor) setItems((current) => [...current, ...page.items]);
    else setItems(page.items);
    setNextCursor(page.nextCursor);
  }, []);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    let active = true;
    getMyProfile()
      .then(async (profile) => {
        if (!active || !profile) return;
        const content = await getProfileContent(profile.id).catch(() => null);
        if (!active) return;
        setAccount({
          displayName: profile.displayName,
          handle: profile.handle,
          avatarAssetId: content?.content.avatar?.assetId ?? null,
        });
      })
      .catch(() => undefined);
    return () => {
      active = false;
    };
  }, [auth.kind]);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    load()
      .catch((caught) => setError(caught instanceof Error ? caught.message : p.loadError))
      .finally(() => setLoading(false));
  }, [auth.kind, load, p.loadError]);

  function resetForm() {
    setTitle('');
    setBody('');
    setAudience('public');
    setAttachments([]);
    setEditing(null);
    setIdempotencyKey(newIdempotencyKey());
  }

  function startEdit(post: PostItem) {
    setEditing(post);
    setTitle(post.title ?? '');
    setBody(post.body);
    setAudience(post.audience);
    setAttachments([]);
    setDeleteId(null);
    setError('');
    setNotice('');
  }

  async function addFiles(fileList: FileList | null) {
    if (!fileList || fileList.length === 0) return;
    setMediaBusy(true);
    setError('');
    setNotice('');
    try {
      for (const file of Array.from(fileList)) {
        const kind = fileKind(file);
        if (!kind) {
          setError(p.unsupportedMedia);
          continue;
        }
        if (attachments.length >= 4) {
          setError(p.mediaTooMany);
          break;
        }
        if (kind === 'audio' && attachments.some((item) => item.kind === 'audio')) {
          setError(p.mediaTooManyAudio);
          continue;
        }
        if (kind === 'video' && attachments.some((item) => item.kind === 'video')) {
          setError(p.mediaTooManyVideo);
          continue;
        }
        let mediaId: string | undefined;
        try {
          const uploaded = await uploadMedia(file);
          mediaId = uploaded.mediaId;
          const placeholder: ComposerAttachment = {
            mediaId,
            kind,
            status: 'queued',
            variants: [],
            alt: '',
          };
          setAttachments((current) => [...current, placeholder]);
          const media = await waitForMedia(mediaId, p.mediaError);
          setAttachments((current) =>
            current.map((item) =>
              item.mediaId === mediaId
                ? { ...item, status: 'ready', variants: media.variants }
                : item,
            ),
          );
        } catch (caught) {
          if (mediaId) {
            await deleteMedia(mediaId).catch(() => undefined);
            setAttachments((current) => current.filter((item) => item.mediaId !== mediaId));
          }
          setError(caught instanceof Error ? caught.message : p.mediaError);
        }
      }
    } finally {
      setMediaBusy(false);
    }
  }

  async function removeAttachment(mediaId: string) {
    setAttachments((current) => current.filter((item) => item.mediaId !== mediaId));
    await deleteMedia(mediaId).catch(() => undefined);
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError('');
    setNotice('');
    try {
      if (editing) {
        await updatePost(editing, { title: title.trim() || null, body, audience });
        setNotice(p.updated);
      } else {
        await createPost(
          {
            title: title.trim() || null,
            body,
            audience,
            attachments: attachments.map((item) => ({
              mediaId: item.mediaId,
              alt: item.alt.trim() || null,
            })),
          },
          idempotencyKey,
        );
        setNotice(p.published);
      }
      resetForm();
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : editing ? p.updateError : p.publishError);
    } finally {
      setBusy(false);
    }
  }

  async function confirmDelete(postId: string) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await deletePost(postId);
      setDeleteId(null);
      if (editing?.id === postId) resetForm();
      setNotice(p.deleted);
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.deleteError);
    } finally {
      setBusy(false);
    }
  }

  async function loadMore() {
    if (!nextCursor) return;
    setBusy(true);
    setError('');
    try {
      await load(nextCursor);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : p.loadError);
    } finally {
      setBusy(false);
    }
  }

  function audienceLabel(value: PostAudience): string {
    return value === 'public'
      ? p.audiencePublic
      : value === 'friends'
        ? p.audienceFriends
        : p.audiencePrivate;
  }

  function formatDate(value: string): string {
    return new Date(value).toLocaleString(locale === 'ro' ? 'ro-RO' : 'en-US', {
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });
  }

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  const uploading = mediaBusy || attachments.some((item) => item.status !== 'ready');
  const submitDisabled = busy || uploading;

  return (
    <Shell user={auth.user}>
      <div className="os-posts-page">
        <header className="os-posts-header">
          <h1>{p.title}</h1>
          <p className="os-posts-subtitle">{p.subtitle}</p>
        </header>

        {error && <ErrorBanner message={error} />}
        {notice && (
          <p role="status" className="os-posts-subtitle">
            {notice}
          </p>
        )}

        <form className="os-composer" onSubmit={(event) => void submit(event)}>
          <UserAvatar name={displayName} avatarAssetId={avatarAssetId} size={40} />
          <div className="os-composer-main">
            {editing && (
              <div className="os-composer-editing">
                <span>{p.editingNote}</span>
                <button
                  type="button"
                  className="os-text-button"
                  onClick={resetForm}
                  disabled={busy}
                >
                  {p.cancelEdit}
                </button>
              </div>
            )}
            <input
              className="os-composer-title"
              aria-label={p.titleLabel}
              value={title}
              maxLength={120}
              placeholder={p.titlePlaceholder}
              onChange={(event) => setTitle(event.target.value)}
            />
            <textarea
              className="os-composer-body"
              aria-label={p.bodyLabel}
              value={body}
              maxLength={2000}
              required
              placeholder={p.bodyPlaceholder}
              onChange={(event) => setBody(event.target.value)}
            />

            {editing
              ? editing.attachments.length > 0 && (
                  <div className="os-composer-media">
                    {editing.attachments.map((attachment) => (
                      <div
                        key={attachment.mediaId}
                        className={`os-composer-media-item${attachment.kind !== 'image' ? ' os-composer-media-full' : ''}`}
                      >
                        {attachment.kind === 'image' ? (
                          <img
                            className="os-composer-media-img"
                            src={mediaUrl(attachment.mediaId, 'thumb')}
                            alt={attachment.alt ?? ''}
                          />
                        ) : attachment.kind === 'audio' ? (
                          <audio
                            controls
                            preload="metadata"
                            src={mediaUrl(attachment.mediaId, 'audio')}
                            style={{ width: '100%', padding: 10 }}
                          />
                        ) : (
                          <video
                            controls
                            preload="metadata"
                            src={mediaUrl(attachment.mediaId, 'video')}
                            {...(attachment.variants.some((variant) => variant.name === 'poster')
                              ? { poster: mediaUrl(attachment.mediaId, 'poster') }
                              : {})}
                            style={{
                              width: '100%',
                              maxHeight: 190,
                              background: '#000',
                              display: 'block',
                            }}
                          />
                        )}
                      </div>
                    ))}
                  </div>
                )
              : attachments.length > 0 && (
                  <div className="os-composer-media">
                    {attachments.map((attachment) => (
                      <div
                        key={attachment.mediaId}
                        className={`os-composer-media-item${attachment.kind !== 'image' ? ' os-composer-media-full' : ''}`}
                      >
                        <button
                          type="button"
                          className="os-composer-media-remove"
                          aria-label={p.removeAttachment}
                          title={p.removeAttachment}
                          disabled={mediaBusy}
                          onClick={() => void removeAttachment(attachment.mediaId)}
                        >
                          ×
                        </button>
                        {attachment.status === 'ready' ? (
                          <>
                            {attachment.kind === 'image' && (
                              <>
                                <img
                                  className="os-composer-media-img"
                                  src={mediaUrl(attachment.mediaId, 'thumb')}
                                  alt={attachment.alt || ''}
                                />
                                <input
                                  className="os-composer-alt"
                                  aria-label={p.altLabel}
                                  placeholder={p.altPlaceholder}
                                  maxLength={300}
                                  value={attachment.alt}
                                  onChange={(event) =>
                                    setAttachments((current) =>
                                      current.map((item) =>
                                        item.mediaId === attachment.mediaId
                                          ? { ...item, alt: event.target.value }
                                          : item,
                                      ),
                                    )
                                  }
                                />
                              </>
                            )}
                            {attachment.kind === 'audio' && (
                              <audio
                                controls
                                preload="metadata"
                                src={mediaUrl(attachment.mediaId, 'audio')}
                                style={{ width: '100%', padding: 10 }}
                              />
                            )}
                            {attachment.kind === 'video' && (
                              <video
                                controls
                                preload="metadata"
                                src={mediaUrl(attachment.mediaId, 'video')}
                                {...(attachment.variants.some(
                                  (variant) => variant.name === 'poster',
                                )
                                  ? { poster: mediaUrl(attachment.mediaId, 'poster') }
                                  : {})}
                                style={{
                                  width: '100%',
                                  maxHeight: 190,
                                  background: '#000',
                                  display: 'block',
                                }}
                              />
                            )}
                          </>
                        ) : (
                          <div className="os-composer-media-processing" role="status">
                            {p.mediaProcessing}
                          </div>
                        )}
                      </div>
                    ))}
                  </div>
                )}

            <div className="os-composer-toolbar">
              <div className="os-composer-tools">
                {!editing && (
                  <label
                    className="os-media-button"
                    title={p.mediaHint}
                    style={{
                      cursor: mediaBusy || attachments.length >= 4 ? 'not-allowed' : 'pointer',
                      opacity: mediaBusy || attachments.length >= 4 ? 0.55 : 1,
                    }}
                  >
                    <span aria-hidden="true">＋</span>
                    {mediaBusy ? p.mediaUploading : p.addMedia}
                    <input
                      type="file"
                      multiple
                      accept={Array.from(ACCEPTED_MEDIA).join(',')}
                      disabled={mediaBusy || attachments.length >= 4}
                      aria-label={p.addMedia}
                      style={{ display: 'none' }}
                      onChange={(event) => {
                        const files = event.target.files;
                        event.target.value = '';
                        void addFiles(files);
                      }}
                    />
                  </label>
                )}
                <label className="os-audience-wrap">
                  <span className="os-visually-hidden">{p.audienceLabel}</span>
                  <select
                    className="os-audience-select"
                    aria-label={p.audienceLabel}
                    value={audience}
                    onChange={(event) => setAudience(event.target.value as PostAudience)}
                  >
                    <option value="public">{p.audiencePublic}</option>
                    <option value="friends">{p.audienceFriends}</option>
                    <option value="private">{p.audiencePrivate}</option>
                  </select>
                </label>
              </div>
              <div className="os-composer-actions">
                {!editing && (
                  <span className="os-char-count" aria-hidden="true">
                    {Math.max(0, 2000 - body.length)}
                  </span>
                )}
                <button type="submit" className="os-post-button" disabled={submitDisabled}>
                  {busy ? (editing ? p.saving : p.publishing) : editing ? p.update : p.publish}
                </button>
              </div>
            </div>
          </div>
        </form>

        <section aria-label={p.myPosts} className="os-feed">
          {loading && <div className="os-feed-empty">{p.loading}</div>}
          {!loading && items.length === 0 && (
            <div className="os-feed-empty">
              <strong>{p.empty}</strong>
              <span>{p.emptyHint}</span>
            </div>
          )}
          {items.map((post) => (
            <article key={post.id} className="os-post-card">
              <UserAvatar name={displayName} avatarAssetId={avatarAssetId} size={40} />
              <div className="os-post-main">
                <header className="os-post-header">
                  <div className="os-post-author">
                    <Link href="/profile" className="os-post-author-link">
                      {displayName}
                    </Link>
                    {handle && <span className="os-post-handle">@{handle}</span>}
                  </div>
                  <div className="os-post-meta">
                    <span className={`os-audience-badge os-audience-${post.audience}`}>
                      {audienceLabel(post.audience)}
                    </span>
                    <time dateTime={post.createdAt}>{formatDate(post.createdAt)}</time>
                    {post.editedAt && <span>· {p.edited}</span>}
                  </div>
                </header>
                {post.status === 'removed' && (
                  <p className="os-post-removed" role="status">
                    {p.removed}
                  </p>
                )}
                {post.title && <h2 className="os-post-title">{post.title}</h2>}
                <p className="os-post-body">{post.body}</p>
                <PostMediaGallery attachments={post.attachments} />
                {post.status === 'active' && (
                  <footer className="os-post-footer">
                    {deleteId === post.id ? (
                      <div className="os-post-confirm">
                        <span>{p.confirmDelete}</span>
                        <button
                          type="button"
                          className="os-post-action danger"
                          disabled={busy}
                          onClick={() => void confirmDelete(post.id)}
                        >
                          {p.confirm}
                        </button>
                        <button
                          type="button"
                          className="os-post-action"
                          disabled={busy}
                          onClick={() => setDeleteId(null)}
                        >
                          {p.cancel}
                        </button>
                      </div>
                    ) : (
                      <>
                        <button
                          type="button"
                          className="os-post-action"
                          disabled={busy}
                          onClick={() => startEdit(post)}
                        >
                          {p.edit}
                        </button>
                        <button
                          type="button"
                          className="os-post-action danger"
                          disabled={busy}
                          onClick={() => setDeleteId(post.id)}
                        >
                          {p.delete}
                        </button>
                      </>
                    )}
                  </footer>
                )}
              </div>
            </article>
          ))}
          {nextCursor && (
            <button
              type="button"
              className="os-load-more"
              disabled={busy}
              onClick={() => void loadMore()}
            >
              {p.loadMore}
            </button>
          )}
        </section>
      </div>
    </Shell>
  );
}
