/**
 * External-link policy shared by profile-data-v2 validation and the trusted renderer.
 * Only ordinary public HTTPS destinations are accepted; labels never hide the host.
 */
const IPV4 = /^\d{1,3}(?:\.\d{1,3}){3}$/;

export function normalizeExternalUrl(value: string): string {
  if (value.length === 0 || value.length > 2048)
    throw new Error('External links must be 1-2048 characters.');
  if (/[\u0000-\u001f\u007f\s]/u.test(value))
    throw new Error('External links must not contain whitespace or control characters.');

  let url: URL;
  try {
    url = new URL(value);
  } catch {
    throw new Error('External links must be absolute URLs.');
  }
  if (url.protocol !== 'https:') throw new Error('External links must use https.');
  if (url.username || url.password) throw new Error('External links must not contain credentials.');

  const host = url.hostname.toLowerCase();
  if (!host || host.includes(':') || host.startsWith('[') || IPV4.test(host))
    throw new Error('External links must use a hostname, not an IP address.');
  if (host === 'localhost' || host.endsWith('.local') || !host.includes('.'))
    throw new Error('External links must use a public hostname.');

  // WHATWG URL serialization lowercases the scheme/host, removes the default port and
  // converts internationalized hosts to punycode.
  return url.href;
}

export function tryNormalizeExternalUrl(value: string): string | undefined {
  try {
    return normalizeExternalUrl(value);
  } catch {
    return undefined;
  }
}

export function externalLinkHost(value: string): string {
  return new URL(normalizeExternalUrl(value)).hostname;
}
