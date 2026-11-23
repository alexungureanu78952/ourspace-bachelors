import { createHash } from 'node:crypto';
import { fail } from '../../contracts/src/diagnostics.js';
import { VERSIONS } from '../../contracts/src/policy.js';
import {
  artifactMetadataSchema,
  artifactMetadataV2Schema,
  runtimeDescriptorSchema,
  runtimeDescriptorV2Schema,
  sourceV2Schema,
} from '../../contracts/src/schemas.js';
import type {
  ArtifactMetadata,
  ArtifactMetadataV2,
  ProfileDataV2,
  ProfileTreeV2,
  RuntimeDescriptor,
  RuntimeDescriptorV2,
  SourceBundleV2,
} from '../../contracts/src/schemas.js';
import { parseJsxV2 } from '../../authoring/src/jsx.js';
import { validateDocument } from '../../document/src/validate.js';
import { parseContract, validateDataV2, validateTreeV2 } from '../../validation/src/contracts.js';
import { validateCssV2 } from '../../validation/src/css.js';
import { validateProfile } from '../../validation/src/profile.js';
export const sha256 = (value: string): string =>
  createHash('sha256').update(value, 'utf8').digest('hex');
const cspHash = (value: string): string =>
  createHash('sha256').update(value, 'utf8').digest('base64');
export function canonicalJson(value: unknown): string {
  if (value === null || typeof value !== 'object') {
    const encoded = JSON.stringify(value);
    if (encoded === undefined) fail('CANONICAL_VALUE', 'Unsupported canonical value');
    return encoded;
  }
  if (Array.isArray(value)) return '[' + value.map(canonicalJson).join(',') + ']';
  return (
    '{' +
    Object.entries(value)
      .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0))
      .map(([key, item]) => JSON.stringify(key) + ':' + canonicalJson(item))
      .join(',') +
    '}'
  );
}
export interface ProfileArtifact {
  html: string;
  headers: Readonly<Record<string, string>>;
  metadata: ArtifactMetadata | ArtifactMetadataV2;
}
export function assembleArtifact(
  source: unknown,
  data: unknown,
  runtimeInput: unknown,
  framingOrigin: string,
): ProfileArtifact {
  const profile = validateProfile(source, data);
  const runtime: RuntimeDescriptor = parseContract(runtimeDescriptorSchema, runtimeInput);
  if (sha256(runtime.code) !== runtime.sha256)
    fail('RUNTIME_INTEGRITY', 'Runtime digest does not match');
  if (/<\/script/i.test(runtime.code))
    fail('RUNTIME_ENCODING', 'Runtime contains an unsafe inline-script delimiter');
  let origin: URL;
  try {
    origin = new URL(framingOrigin);
  } catch {
    fail('FRAME_ORIGIN', 'Expected an exact trusted framing origin');
  }
  if (
    !['https:', 'http:'].includes(origin.protocol) ||
    origin.origin !== framingOrigin ||
    origin.username ||
    origin.password
  )
    fail('FRAME_ORIGIN', 'Expected an exact HTTP(S) origin');
  const payload = canonicalJson({ tree: profile.tree, data: profile.data }).replaceAll(
    '<',
    '\\u003c',
  );
  const html =
    '<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>OurSpace profile</title><style>' +
    profile.css +
    '</style></head><body><div id="root"></div><script id="profile-data" type="application/json">' +
    payload +
    '</script><script>' +
    runtime.code +
    '</script></body></html>';
  const headers = {
    'Content-Type': 'text/html; charset=utf-8',
    'Content-Security-Policy':
      "default-src 'none'; script-src 'sha256-" +
      cspHash(runtime.code) +
      "'; style-src 'sha256-" +
      cspHash(profile.css) +
      "'; connect-src 'none'; img-src 'none'; font-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors " +
      framingOrigin +
      '; sandbox allow-scripts',
    'X-Content-Type-Options': 'nosniff',
    'Referrer-Policy': 'no-referrer',
    'Cache-Control': 'no-store',
  };
  const metadata = parseContract(artifactMetadataSchema, {
    artifactFormatVersion: VERSIONS.artifact,
    sourceSchemaVersion: VERSIONS.source,
    treeSchemaVersion: VERSIONS.tree,
    dataSchemaVersion: VERSIONS.data,
    runtimeVersion: VERSIONS.runtime,
    policyVersion: VERSIONS.policy,
    sourceDigest: sha256(canonicalJson(profile.source)),
    runtimeDigest: runtime.sha256,
    htmlDigest: sha256(html),
    headersDigest: sha256(canonicalJson(headers)),
  });
  return { html, headers, metadata };
}

function trustedOrigin(framingOrigin: string): string {
  let origin: URL;
  try {
    origin = new URL(framingOrigin);
  } catch {
    fail('FRAME_ORIGIN', 'Expected an exact trusted framing origin');
  }
  if (
    !['https:', 'http:'].includes(origin.protocol) ||
    origin.origin !== framingOrigin ||
    origin.username ||
    origin.password
  )
    fail('FRAME_ORIGIN', 'Expected an exact HTTP(S) origin');
  return origin.origin;
}

function validateSourceV2(value: unknown): SourceBundleV2 {
  const bundle = parseContract(sourceV2Schema, value);
  const bytes = Buffer.byteLength(JSON.stringify(bundle), 'utf8');
  if (bytes > 65536) fail('SIZE_LIMIT', 'Source bundle exceeds byte limits');
  return bundle;
}

/**
 * Uploading a profile picture is an explicit action, so an existing document that still says avatar "none"
 * defaults to a circle. The visual editor can still choose rounded/square; removing the picture hides it.
 */
function withDefaultAvatarShape(document: unknown, content: ProfileDataV2): unknown {
  if (!content.avatar || document === null || typeof document !== 'object') return document;
  const copy = JSON.parse(JSON.stringify(document)) as {
    layout?: { regions?: { main?: unknown[]; aside?: unknown[] } };
  };
  for (const component of [
    ...(copy.layout?.regions?.main ?? []),
    ...(copy.layout?.regions?.aside ?? []),
  ]) {
    if (component && typeof component === 'object') {
      const item = component as { type?: unknown; avatar?: unknown };
      if (item.type === 'header' && (item.avatar === undefined || item.avatar === 'none'))
        item.avatar = 'circle';
    }
  }
  return copy;
}

function assembleV2(
  bundle: SourceBundleV2,
  content: ProfileDataV2,
  tree: ProfileTreeV2,
  css: string,
  runtimeInput: unknown,
  framingOrigin: string,
  assetOrigin = '',
): ProfileArtifact {
  const runtime: RuntimeDescriptorV2 = parseContract(runtimeDescriptorV2Schema, runtimeInput);
  if (sha256(runtime.code) !== runtime.sha256)
    fail('RUNTIME_INTEGRITY', 'Runtime digest does not match');
  if (/<\/script/i.test(runtime.code))
    fail('RUNTIME_ENCODING', 'Runtime contains an unsafe inline-script delimiter');
  const origin = trustedOrigin(framingOrigin);
  const assets = assetOrigin ? trustedOrigin(assetOrigin) : '';
  const payload = canonicalJson({ tree, data: content, assetOrigin: assets }).replaceAll(
    '<',
    '\\u003c',
  );
  const html =
    '<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>OurSpace profile</title><style>' +
    css +
    '</style></head><body><div id="root"></div><script id="profile-data" type="application/json">' +
    payload +
    '</script><script>' +
    runtime.code +
    '</script></body></html>';
  const headers = {
    'Content-Type': 'text/html; charset=utf-8',
    'Content-Security-Policy':
      "default-src 'none'; script-src 'sha256-" +
      cspHash(runtime.code) +
      "'; style-src 'sha256-" +
      cspHash(css) +
      "'; connect-src 'none'; img-src " +
      (assets || "'none'") +
      "; font-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors " +
      origin +
      '; sandbox allow-scripts allow-popups allow-popups-to-escape-sandbox',
    'X-Content-Type-Options': 'nosniff',
    'Referrer-Policy': 'no-referrer',
    'Cache-Control': 'no-store',
  };
  const metadata = parseContract(artifactMetadataV2Schema, {
    artifactFormatVersion: VERSIONS.artifactV2,
    sourceSchemaVersion: VERSIONS.sourceV2,
    documentSchemaVersion: VERSIONS.document,
    compilerVersion: VERSIONS.compiler,
    treeSchemaVersion: VERSIONS.treeV2,
    dataSchemaVersion: VERSIONS.dataV2,
    runtimeVersion: VERSIONS.runtimeV2,
    policyVersion: VERSIONS.policyV2,
    sourceDigest: sha256(canonicalJson(bundle)),
    runtimeDigest: runtime.sha256,
    htmlDigest: sha256(html),
    headersDigest: sha256(canonicalJson(headers)),
  });
  return { html, headers, metadata };
}

/**
 * profile-artifact-v2: validates a document bundle (profile.json) and content, compiles the
 * document with the pure compiler, then assembles the trusted runtime payload.
 */
export function assembleDocumentArtifact(
  source: unknown,
  data: unknown,
  runtimeInput: unknown,
  framingOrigin: string,
  assetOrigin = '',
): ProfileArtifact {
  const bundle = validateSourceV2(source);
  if (bundle.manifest.authoring !== 'document')
    fail('SOURCE_AUTHORING', 'Expected a document bundle', 'source.manifest.authoring');
  const content = validateDataV2(data);
  let document: unknown;
  try {
    document = JSON.parse(bundle.files['profile.json'] ?? '');
  } catch {
    fail('DOCUMENT_SYNTAX', 'profile.json is not valid JSON', 'source.files.profile.json');
  }
  const validated = validateDocument(withDefaultAvatarShape(document, content), content);
  if (!validated.ok) {
    const first = validated.diagnostics.find((item) => item.severity === 'error');
    fail(first?.code ?? 'DOCUMENT_INVALID', first?.message ?? 'Document rejected', first?.path);
  }
  return assembleV2(
    bundle,
    content,
    validated.tree,
    validated.css,
    runtimeInput,
    framingOrigin,
    assetOrigin,
  );
}

/**
 * profile-artifact-v2 for an ejected code bundle: constrained binding components and CSS.
 * The ejected source cannot be turned back into a document.
 */
export function assembleCodeArtifact(
  source: unknown,
  data: unknown,
  runtimeInput: unknown,
  framingOrigin: string,
  assetOrigin = '',
): ProfileArtifact {
  const bundle = validateSourceV2(source);
  if (bundle.manifest.authoring !== 'code')
    fail('SOURCE_AUTHORING', 'Expected a code bundle', 'source.manifest.authoring');
  const content = validateDataV2(data);
  const tree = validateTreeV2(parseJsxV2(bundle.files['Profile.tsx'] ?? ''));
  const css = validateCssV2(bundle.files['styles.css'] ?? '');
  return assembleV2(bundle, content, tree, css, runtimeInput, framingOrigin, assetOrigin);
}

/** Dispatches a profile-source-v2 bundle on its authoring mode. */
export function assembleArtifactV2(
  source: unknown,
  data: unknown,
  runtimeInput: unknown,
  framingOrigin: string,
  assetOrigin = '',
): ProfileArtifact {
  const bundle = validateSourceV2(source);
  return bundle.manifest.authoring === 'document'
    ? assembleDocumentArtifact(bundle, data, runtimeInput, framingOrigin, assetOrigin)
    : assembleCodeArtifact(bundle, data, runtimeInput, framingOrigin, assetOrigin);
}
