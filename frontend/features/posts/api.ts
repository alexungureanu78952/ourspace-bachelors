import { getCsrf } from '@/shared/api/http';

export type PostAudience = 'public' | 'friends' | 'private';
export type MediaKind = 'image' | 'audio' | 'video';

export type MediaVariantSummary = {
  name: string;
  contentType: string;
  byteSize: number;
  width: number | null;
  height: number | null;
  durationMs: number | null;
};

export type PostAttachment = {
  mediaId: string;
  kind: MediaKind;
  alt: string | null;
  width: number | null;
  height: number | null;
  durationMs: number | null;
  variants: MediaVariantSummary[];
};

export type PostItem = {
  id: string;
  authorId: string;
  title: string | null;
  body: string;
  audience: PostAudience;
  status: 'active' | 'removed' | 'deleted';
  version: number;
  createdAt: string;
  editedAt: string | null;
  attachments: PostAttachment[];
};

export type PostPage = {
  items: PostItem[];
  nextCursor: string | null;
};

export type MediaUploadResponse = {
  mediaId: string;
  kind: MediaKind;
  status: string;
};

export type MediaStatusResponse = {
  mediaId: string;
  kind: MediaKind;
  status: 'queued' | 'processing' | 'ready' | 'failed';
  contentType: string;
  originalSizeBytes: number;
  failureReason: string | null;
  width: number | null;
  height: number | null;
  durationMs: number | null;
  variants: MediaVariantSummary[];
  attachedPostId: string | null;
  createdAt: string;
};

export class PostsApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = 'PostsApiError';
  }
}

async function errorFrom(res: Response, fallback: string): Promise<Error> {
  const body = (await res.json().catch(() => ({}))) as { detail?: string; title?: string };
  return new PostsApiError(body.detail ?? body.title ?? `${fallback} (${res.status}).`, res.status);
}

export function mediaUrl(mediaId: string, variant: string): string {
  return `/bff/post-media/${mediaId}/${variant}`;
}

export async function getMyPosts(cursor?: string): Promise<PostPage> {
  const query = cursor ? `?limit=20&cursor=${encodeURIComponent(cursor)}` : '?limit=20';
  const res = await fetch(`/bff/posts/me${query}`, { cache: 'no-store' });
  if (!res.ok) throw await errorFrom(res, 'Loading posts failed');
  return res.json() as Promise<PostPage>;
}

export async function createPost(
  input: {
    title?: string | null;
    body: string;
    audience: PostAudience;
    attachments?: { mediaId: string; alt?: string | null }[];
  },
  idempotencyKey: string,
): Promise<PostItem> {
  const csrf = await getCsrf();
  const res = await fetch('/bff/posts', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'X-CSRF-TOKEN': csrf,
      'Idempotency-Key': idempotencyKey,
    },
    body: JSON.stringify(input),
    cache: 'no-store',
  });
  if (!res.ok) throw await errorFrom(res, 'Publishing post failed');
  return res.json() as Promise<PostItem>;
}

export async function updatePost(
  post: PostItem,
  input: { title?: string | null; body: string; audience: PostAudience },
): Promise<PostItem> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/posts/${post.id}`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'X-CSRF-TOKEN': csrf,
      'If-Match': `"${post.version}"`,
    },
    body: JSON.stringify(input),
    cache: 'no-store',
  });
  if (!res.ok) throw await errorFrom(res, 'Updating post failed');
  return res.json() as Promise<PostItem>;
}

export async function deletePost(postId: string): Promise<void> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/posts/${postId}`, {
    method: 'DELETE',
    headers: { 'X-CSRF-TOKEN': csrf },
    cache: 'no-store',
  });
  if (!res.ok) throw await errorFrom(res, 'Deleting post failed');
}

export async function uploadMedia(file: File): Promise<MediaUploadResponse> {
  const csrf = await getCsrf();
  const res = await fetch('/bff/posts/media', {
    method: 'POST',
    headers: {
      'Content-Type': file.type || 'application/octet-stream',
      'X-CSRF-TOKEN': csrf,
    },
    body: file,
    cache: 'no-store',
  });
  if (!res.ok) throw await errorFrom(res, 'Uploading media failed');
  return res.json() as Promise<MediaUploadResponse>;
}

export async function getMedia(mediaId: string): Promise<MediaStatusResponse> {
  const res = await fetch(`/bff/posts/media/${mediaId}`, { cache: 'no-store' });
  if (!res.ok) throw await errorFrom(res, 'Loading media failed');
  return res.json() as Promise<MediaStatusResponse>;
}

export async function deleteMedia(mediaId: string): Promise<void> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/posts/media/${mediaId}`, {
    method: 'DELETE',
    headers: { 'X-CSRF-TOKEN': csrf },
    cache: 'no-store',
  });
  if (!res.ok && res.status !== 404) throw await errorFrom(res, 'Removing media failed');
}
