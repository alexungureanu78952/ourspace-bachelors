export async function getCsrf(): Promise<string> {
  const res = await fetch('/bff/csrf', { cache: 'no-store' });
  if (!res.ok) throw new Error('Failed to get CSRF token');
  const data = (await res.json()) as { token: string };
  return data.token;
}

export async function postJson<T>(path: string, body?: unknown): Promise<T> {
  const csrf = await getCsrf();
  const res = await fetch(path, {
    method: 'POST',
    headers: {
      'X-CSRF-TOKEN': csrf,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { detail?: string; title?: string };
    throw new Error(err.detail ?? err.title ?? `Request failed (${res.status}).`);
  }
  return res.json() as Promise<T>;
}
