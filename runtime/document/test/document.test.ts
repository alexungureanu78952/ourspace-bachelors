import test from 'node:test';
import assert from 'node:assert/strict';
import { renderToStaticMarkup } from 'react-dom/server';
import { ContractError } from '../../contracts/src/diagnostics.js';
import { VERSIONS } from '../../contracts/src/policy.js';
import type { ProfileDataV2 } from '../../contracts/src/schemas.js';
import { upgradeDataV1, validateDataV2 } from '../../validation/src/contracts.js';
import { validateCssV2 } from '../../validation/src/css.js';
import { renderProfile } from '../../renderer/src/render.js';
import {
  assembleArtifact,
  assembleCodeArtifact,
  assembleDocumentArtifact,
  canonicalJson,
  sha256,
} from '../../artifacts/src/assemble.js';
import { dataFixture, sourceFixture } from '../../profile-v1/fixture.js';
import { parseJsxV2 } from '../../authoring/src/jsx.js';
import { compileDocument } from '../src/compile.js';
import {
  BACKGROUND_PATTERNS,
  DIVIDER_STYLES,
  FONT_IDS,
  LAYOUT_KINDS,
  PATTERN_SCALES,
  SURFACES,
} from '../src/catalog.js';
import { printJsx, printSource } from '../src/print.js';
import { validateDocument } from '../src/validate.js';
import {
  TEMPLATES,
  TEMPLATE_IDS,
  buildTemplateDocument,
  expandPlan,
  getTemplate,
} from '../src/templates.js';
import type { ProfileComponent, ProfileDocument } from '../src/schema.js';

const data: ProfileDataV2 = {
  schemaVersion: VERSIONS.dataV2,
  displayName: 'Alex & friends',
  tagline: 'A quiet corner',
  mood: 'Curious',
  bio: 'My corner of OurSpace. Text is always escaped.',
  sections: [
    { id: 'about', heading: 'About me', body: 'A flexible profile.' },
    { id: 'now', heading: 'Now', body: 'Building a profile document.' },
  ],
  lists: [
    { id: 'music', title: 'Music', items: ['Ambient', 'Jazz'] },
    { id: 'films', title: 'Films', items: ['Arrival'] },
  ],
  facts: [
    {
      id: 'basics',
      title: 'Basics',
      items: [
        { label: 'Location', value: 'Bucharest' },
        { label: 'Languages', value: 'Romanian, English' },
      ],
    },
  ],
  links: [
    { id: 'blog', label: 'My blog', url: 'https://example.com/notes' },
    { id: 'photos', label: 'Photos', url: 'https://photos.example.org/' },
  ],
};

const header: ProfileComponent = {
  type: 'header',
  id: 'header',
  showTagline: true,
  showMood: true,
  avatar: 'none',
};

const document: ProfileDocument = {
  schemaVersion: VERSIONS.document,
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
    background: {
      kind: 'linear',
      angle: 135,
      stops: [
        { color: '#101322', at: 0 },
        { color: '#1a2740', at: 100 },
      ],
    },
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
  layout: {
    kind: 'two-column',
    regions: {
      main: [
        header,
        { type: 'about', id: 'about', heading: 'Hello', style: { surface: 'card' } },
        { type: 'section', id: 'now', contentId: 'now', variant: 'quote' },
        { type: 'list', id: 'music', contentId: 'music', presentation: 'chips' },
        { type: 'facts', id: 'facts', contentId: 'basics', presentation: 'grid' },
        { type: 'links', id: 'links', heading: 'Find me', presentation: 'buttons' },
        { type: 'divider', id: 'divider', divider: 'dots' },
      ],
      aside: [
        { type: 'sections', id: 'all-sections', variant: 'plain', columns: '1' },
        { type: 'list', id: 'films', contentId: 'films', presentation: 'numbered' },
      ],
    },
    socialSlots: [
      { slot: 'top-friends', placement: 'after' },
      { slot: 'guestbook', placement: 'aside' },
    ],
  },
};

const documentFor = (...components: ProfileComponent[]): ProfileDocument => ({
  ...document,
  layout: { ...document.layout, kind: 'single', regions: { main: components }, socialSlots: [] },
});

void test('the document compiler is deterministic and produces a validated tree and stylesheet', () => {
  const first = compileDocument(document);
  const second = compileDocument(document);
  assert.deepEqual(first, second);
  assert.equal(first.tree.schemaVersion, VERSIONS.treeV2);
  assert.equal(validateCssV2(first.css), first.css);
  assert.match(first.css, /linear-gradient\(135deg/);
  assert.match(first.css, /\.os-profile/);
  // Accent surfaces must use accentText for the header's secondary lines too.
  assert.match(first.css, /\.os-surface-accent \.os-tagline, \.os-surface-accent \.os-mood/);
  // The whole document paints the theme background, so the iframe has no white gutter.
  assert.match(first.css, /html, body \{ margin: 0; min-height: 100vh; background: /);
  const validation = validateDocument(document, data);
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  assert.deepEqual(validation.diagnostics, []);
});

void test('pattern backgrounds compile to lightweight CSS gradients within the policy limits', () => {
  for (const pattern of BACKGROUND_PATTERNS) {
    for (const scale of PATTERN_SCALES) {
      const candidate: ProfileDocument = {
        ...document,
        theme: {
          ...document.theme,
          background: { kind: 'pattern', pattern, ink: '#5ad1a5', scale },
        },
      };
      const compiled = compileDocument(candidate);
      assert.equal(validateCssV2(compiled.css), compiled.css, `${pattern}/${scale}`);
      assert.match(
        compiled.css,
        /html, body \{ margin: 0; min-height: 100vh; background: .*gradient\(/,
        `${pattern}/${scale}`,
      );
      const validation = validateDocument(candidate, data);
      assert.equal(validation.ok, true, `${pattern}/${scale}`);
      if (validation.ok)
        assert.deepEqual(
          validation.diagnostics.filter((item) => item.code === 'CONTRAST_LOW'),
          [],
          `${pattern}/${scale}`,
        );
    }
  }
});

void test('every catalog component validates, compiles and renders content as text', () => {
  const components: ProfileComponent[] = [
    header,
    { type: 'about', id: 'about' },
    { type: 'section', id: 'now', contentId: 'now', variant: 'plain' },
    { type: 'sections', id: 'sections', variant: 'highlight', columns: 'auto' },
    { type: 'list', id: 'music', contentId: 'music', presentation: 'bullets' },
    { type: 'facts', id: 'facts', contentId: 'basics', presentation: 'rows' },
    { type: 'links', id: 'links', presentation: 'buttons' },
    { type: 'links', id: 'links-list', presentation: 'list' },
    { type: 'divider', id: 'line', divider: 'line' },
    { type: 'divider', id: 'space', divider: 'space' },
  ];
  for (const component of components) {
    const validation = validateDocument(documentFor(component), data);
    assert.equal(validation.ok, true, component.type);
    if (!validation.ok) continue;
    const html = renderToStaticMarkup(renderProfile(validation.tree, data));
    assert.ok(html.startsWith('<main'), component.type);
    assert.ok(!html.includes('<script'), component.type);
    if (component.type === 'header') {
      assert.match(html, /Alex &amp; friends/);
      assert.match(html, /A quiet corner/);
      assert.match(html, /Mood: /);
    }
    if (component.type === 'links') {
      assert.match(html, /<nav class="os-links/);
      assert.match(html, /href="https:\/\/example\.com\/notes"/);
      assert.match(html, /My blog \(example\.com\)/);
      assert.match(html, /rel="noopener noreferrer nofollow ugc"/);
    }
  }
});

void test('every divider type composes with every flat, card, outlined and accent surface', () => {
  for (const divider of DIVIDER_STYLES)
    for (const surface of SURFACES) {
      const component: ProfileComponent = {
        type: 'divider',
        id: `${divider}-${surface}`,
        divider,
        style: { surface },
      };
      const validation = validateDocument(documentFor(component), data);
      assert.equal(validation.ok, true, `${divider}/${surface}`);
      if (!validation.ok) continue;
      const html = renderToStaticMarkup(renderProfile(validation.tree, data));
      assert.ok(html.includes(`os-divider-${divider}`), `${divider} modifier`);
      if (surface !== 'plain') assert.ok(html.includes(`os-surface-${surface}`));
      if (divider === 'line' && surface !== 'plain')
        assert.ok(validation.css.includes(`.os-divider-line.os-surface-${surface}`));
      if (divider === 'dots' && surface === 'accent')
        assert.match(validation.css, /\.os-divider-dots\.os-surface-accent span/);
    }
});

void test('external links enforce the public HTTPS policy and display the destination host', () => {
  for (const url of [
    'javascript:alert(1)',
    'data:text/html,<script>alert(1)</script>',
    'http://example.com/',
    'https://user:pass@example.com/',
    'https://127.0.0.1/',
    'https://[::1]/',
    'https://localhost/',
    'https://printer.local/',
    'https://example.com/a b',
    'JaVaScRiPt:alert(1)',
  ]) {
    assert.throws(
      () =>
        validateDataV2({
          ...data,
          links: [{ id: 'bad', label: 'Bad', url }],
        }),
      ContractError,
      url,
    );
  }

  const international = validateDataV2({
    ...data,
    links: [
      { id: 'blog', label: 'Blog', url: 'https://münich.example/notes' },
      { id: 'empty', label: 'Root', url: 'https://example.com:443' },
    ],
  });
  const validation = validateDocument(
    documentFor({ type: 'links', id: 'links', presentation: 'buttons' }),
    international,
  );
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  const html = renderToStaticMarkup(renderProfile(validation.tree, international));
  assert.match(html, /href="https:\/\/xn--mnich-kva\.example\/notes"/);
  assert.match(html, /Blog \(xn--mnich-kva\.example\)/);
  assert.match(html, /href="https:\/\/example\.com\/"/);
  assert.match(html, /Root \(example\.com\)/);
  assert.match(html, /target="_blank"/);
  assert.throws(
    () =>
      parseJsxV2(
        'export default function Profile({ data }) { return <main><a href="https://example.com">x</a></main>; }',
      ),
    ContractError,
  );
});

void test('header supports start, center and end alignment around the avatar', () => {
  for (const align of ['start', 'center', 'end'] as const) {
    const validation = validateDocument(
      documentFor({
        ...header,
        avatar: 'circle',
        style: { align },
      }),
      { ...data, avatar: { assetId: 'a'.repeat(32), alt: 'Portrait' } },
    );
    assert.equal(validation.ok, true, align);
    if (!validation.ok) continue;
    const html = renderToStaticMarkup(
      renderProfile(
        validation.tree,
        { ...data, avatar: { assetId: 'a'.repeat(32), alt: 'Portrait' } },
        'https://content.example.test',
      ),
    );
    assert.match(html, /<div class="os-header-text"[^>]*>/);
    assert.match(html, /<div class="os-header-text"[^>]*>.*<h1>Alex &amp; friends<\/h1>/);
    if (align !== 'start') assert.match(html, new RegExp('os-header[^"]*os-align-' + align));
  }
});

void test('the sections component renders only items no section component placed', () => {
  const validation = validateDocument(
    documentFor(
      header,
      { type: 'section', id: 'about', contentId: 'about', variant: 'plain' },
      { type: 'sections', id: 'rest', variant: 'plain', columns: '1' },
    ),
    data,
  );
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  const html = renderToStaticMarkup(renderProfile(validation.tree, data));
  assert.equal((html.match(/About me/g) ?? []).length, 1);
  assert.equal((html.match(/Now/g) ?? []).length, 1);
});

void test('a document without a header gets exactly one fallback h1', () => {
  const validation = validateDocument(
    documentFor({ type: 'about', id: 'about', heading: 'Hello' }),
    data,
  );
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  const html = renderToStaticMarkup(renderProfile(validation.tree, data));
  assert.equal((html.match(/<h1/g) ?? []).length, 1);
  assert.match(html, /Alex &amp; friends/);
});

void test('dangling content references are document diagnostics with JSON pointers', () => {
  const validation = validateDocument(
    documentFor({ type: 'list', id: 'missing', contentId: 'nope', presentation: 'chips' }),
    data,
  );
  assert.equal(validation.ok, false);
  if (validation.ok) return;
  const finding = validation.diagnostics.find((item) => item.code === 'DOCUMENT_CONTENT_MISSING');
  assert.ok(finding);
  assert.equal(finding.path, '/layout/regions/main/0/contentId');
});

void test('unknown fields, duplicate ids, multiple headers and single-layout asides are rejected', () => {
  const variants: unknown[] = [
    { ...document, extra: true },
    { ...document, layout: { ...document.layout, regions: { main: [header, header] } } },
    {
      ...documentFor(header, { ...header, id: 'header' }),
      layout: {
        kind: 'single',
        regions: { main: [header, { ...header, id: 'other' }] },
        socialSlots: [],
      },
    },
    {
      ...document,
      layout: {
        ...document.layout,
        kind: 'single',
        regions: { main: [header], aside: [{ type: 'about', id: 'a' }] },
      },
    },
    documentFor(header, {
      type: 'header',
      id: 'second',
      showTagline: false,
      showMood: false,
      avatar: 'none',
    }),
  ];
  for (const variant of variants) assert.equal(validateDocument(variant, data).ok, false);
});

void test('header, about, sections and facts are unique, while lists and dividers may repeat', () => {
  for (const [components, code] of [
    [
      [
        { type: 'about', id: 'one', heading: 'One' },
        { type: 'about', id: 'two', heading: 'Two' },
      ],
      'DOCUMENT_MULTIPLE_ABOUT',
    ],
    [
      [
        { type: 'facts', id: 'one', contentId: 'basics', presentation: 'rows' },
        { type: 'facts', id: 'two', contentId: 'basics', presentation: 'grid' },
      ],
      'DOCUMENT_MULTIPLE_FACTS',
    ],
    [
      [
        { type: 'sections', id: 'one', variant: 'plain', columns: '1' },
        { type: 'sections', id: 'two', variant: 'plain', columns: 'auto' },
      ],
      'DOCUMENT_MULTIPLE_SECTIONS',
    ],
  ] as const) {
    const validation = validateDocument(
      documentFor(...(components as unknown as ProfileComponent[])),
      data,
    );
    assert.equal(validation.ok, false);
    if (validation.ok) continue;
    assert.ok(validation.diagnostics.some((item) => item.code === code));
  }

  assert.equal(
    validateDocument(
      documentFor(
        { type: 'list', id: 'music-a', contentId: 'music', presentation: 'chips' },
        { type: 'list', id: 'music-b', contentId: 'films', presentation: 'bullets' },
        { type: 'divider', id: 'line-a', divider: 'line' },
        { type: 'divider', id: 'line-b', divider: 'dots' },
      ),
      data,
    ).ok,
    true,
  );
});

void test('facts render as label/value pairs without a group title', () => {
  const validation = validateDocument(
    documentFor({ type: 'facts', id: 'facts', contentId: 'basics', presentation: 'rows' }),
    data,
  );
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  const html = renderToStaticMarkup(renderProfile(validation.tree, data));
  assert.match(html, /<dt><strong>Location<\/strong><\/dt><dd>Bucharest<\/dd>/);
  assert.ok(!html.includes('Basics'));
});

void test('more than forty components is a size diagnostic', () => {
  const divider = (index: number): ProfileComponent => ({
    type: 'divider',
    id: 'divider-' + String(index),
    divider: 'line',
  });
  const validation = validateDocument({
    ...document,
    layout: {
      kind: 'two-column',
      regions: {
        main: Array.from({ length: 20 }, (_, index) => divider(index)),
        aside: Array.from({ length: 21 }, (_, index) => divider(index + 20)),
      },
      socialSlots: [],
    },
  });
  assert.equal(validation.ok, false);
  if (validation.ok) return;
  assert.ok(validation.diagnostics.some((item) => item.code === 'DOCUMENT_TOO_MANY_COMPONENTS'));
});

void test('low contrast is a warning, never a build failure', () => {
  const lowContrast: ProfileDocument = {
    ...document,
    theme: {
      ...document.theme,
      palette: { ...document.theme.palette, text: '#222222', surface: '#333333' },
    },
  };
  const validation = validateDocument(lowContrast, data);
  assert.equal(validation.ok, true);
  if (!validation.ok) return;
  assert.ok(
    validation.diagnostics.some(
      (item) => item.code === 'CONTRAST_LOW' && item.severity === 'warning',
    ),
  );
});

void test('every font id and layout kind compiles', () => {
  for (const font of FONT_IDS)
    for (const kind of LAYOUT_KINDS) {
      const variant: ProfileDocument = {
        ...document,
        theme: {
          ...document.theme,
          typography: { ...document.theme.typography, headingFont: font, bodyFont: font },
        },
        layout: {
          ...document.layout,
          kind,
          regions: {
            main: [header],
            ...(kind === 'single' ? {} : { aside: [{ type: 'about', id: 'about' }] }),
          },
          socialSlots: [],
        },
      };
      assert.equal(validateDocument(variant, data).ok, true, font + ' ' + kind);
    }
});

void test('policy v2 accepts the new functions and exact pseudo-classes', () => {
  for (const css of [
    '.x:hover, .y:focus, .z:focus-visible { background: linear-gradient(135deg, #aabbcc 0%, #112233 100%); }',
    '.x { background: radial-gradient(circle at 50% 0%, rgba(10, 20, 30, 0.5) 0%, #112233 100%); }',
    '.x { grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)); }',
    '.x { text-transform: uppercase; list-style-type: none; overflow-wrap: anywhere; aspect-ratio: 1; object-fit: cover; grid-column: 2; }',
  ])
    assert.equal(validateCssV2(css), css);
});

void test('policy v2 rejects pseudo-elements, other pseudo-classes and unsafe selectors', () => {
  for (const css of [
    '.x::before { color: #ffffff; }',
    '.x:visited { color: #ffffff; }',
    '.x:not(.y) { color: #ffffff; }',
    '.x:has(.y) { color: #ffffff; }',
    '.x > .y { color: #ffffff; }',
    '.x * { color: #ffffff; }',
    '.x[href] { color: #ffffff; }',
    '.x:focus:hover { color: #ffffff; }',
    '.x:hover.y { color: #ffffff; }',
    '@media (min-width: 1px) { .x { color: #ffffff; } }',
    '.x { background: url(/steal); }',
    '.x { background: linear-gradient(red, blue); }',
    '.x { color: var(--secret); }',
    '.x { color: #ffffff !important; }',
    '.x { --custom: #ffffff; }',
    '.x { transition: color 1s; }',
    '.x { animation: spin 1s; }',
    String.raw`.x { background: u\72l(/steal); }`,
  ])
    assert.throws(() => validateCssV2(css), ContractError, css);
});

void test('legacy v1 data upgrades to v2 without losing its text', () => {
  const upgraded = upgradeDataV1(dataFixture);
  assert.equal(upgraded.schemaVersion, VERSIONS.dataV2);
  assert.equal(upgraded.displayName, dataFixture.displayName);
  assert.equal(upgraded.bio, dataFixture.bio);
  assert.deepEqual(
    upgraded.sections.map((section) => [section.heading, section.body]),
    dataFixture.sections.map((section) => [section.heading, section.body]),
  );
  assert.deepEqual(upgraded.lists, []);
  assert.deepEqual(upgraded.facts, []);
  assert.equal(validateDataV2(upgraded).displayName, dataFixture.displayName);
});

const runtimeV1 = {
  runtimeVersion: VERSIONS.runtime,
  policyVersion: VERSIONS.policy,
  treeSchemaVersion: VERSIONS.tree,
  code: 'console.log("trusted-runtime")',
  sha256: sha256('console.log("trusted-runtime")'),
};
const runtimeV2 = {
  runtimeVersion: VERSIONS.runtimeV2,
  policyVersion: VERSIONS.policyV2,
  treeSchemaVersion: VERSIONS.treeV2,
  code: 'console.log("trusted-runtime")',
  sha256: sha256('console.log("trusted-runtime")'),
};
const documentSource = {
  manifest: {
    schemaVersion: VERSIONS.sourceV2,
    runtimeVersion: VERSIONS.runtimeV2,
    policyVersion: VERSIONS.policyV2,
    entryPoint: 'profile.json',
    authoring: 'document',
  },
  files: { 'profile.json': JSON.stringify(document) },
};

void test('the ejected source parses back into the exact compiled tree', () => {
  const compiled = compileDocument(document);
  const printed = printJsx(compiled.tree);
  assert.deepEqual(parseJsxV2(printed), compiled.tree);
  assert.match(printed, /<Section id="now" variant="quote" \/>/);
  assert.match(printed, /<List id="music" presentation="chips" \/>/);
  assert.match(printed, /<Facts id="basics" presentation="grid" \/>/);
  assert.match(printed, /<Sections \/>/);
  const tricky = validateDocument(
    documentFor(header, { type: 'about', id: 'about', heading: 'Say "hi" & {wave} <now>' }),
    data,
  );
  assert.equal(tricky.ok, true);
  if (!tricky.ok) return;
  const parsed = parseJsxV2(printJsx(tricky.tree));
  assert.match(JSON.stringify(parsed), /Say \\"hi\\" & \{wave\} <now>/);
});

void test('an ejected code bundle builds an artifact with the v2 contract', () => {
  const compiled = compileDocument(document);
  const source = printSource(compiled.tree, compiled.css);
  assert.equal(source.manifest.authoring, 'code');
  const artifact = assembleCodeArtifact(source, data, runtimeV2, 'https://app.example.test');
  assert.equal(artifact.metadata.artifactFormatVersion, VERSIONS.artifactV2);
  assert.equal(artifact.metadata.sourceDigest, sha256(canonicalJson(source)));
  assert.match(artifact.html, /Alex & friends/);
});

void test('artifact v2 binds the document, content, compiler and policy versions', () => {
  const artifact = assembleDocumentArtifact(
    documentSource,
    data,
    runtimeV2,
    'https://app.example.test',
  );
  assert.equal(artifact.metadata.artifactFormatVersion, VERSIONS.artifactV2);
  assert.equal(artifact.metadata.documentSchemaVersion, VERSIONS.document);
  assert.equal(artifact.metadata.compilerVersion, VERSIONS.compiler);
  assert.equal(artifact.metadata.sourceDigest, sha256(canonicalJson(documentSource)));
  assert.equal(artifact.metadata.htmlDigest, sha256(artifact.html));
  assert.match(artifact.headers['Content-Security-Policy'] ?? '', /img-src 'none'/);
  assert.match(
    artifact.headers['Content-Security-Policy'] ?? '',
    /sandbox allow-scripts allow-popups allow-popups-to-escape-sandbox/,
  );
  assert.ok(artifact.html.includes('Alex &amp; friends') === false);
  assert.ok(artifact.html.includes('Alex & friends'));
  const hostile = assembleDocumentArtifact(
    documentSource,
    { ...data, displayName: '</script><script>steal()</script>' },
    runtimeV2,
    'https://app.example.test',
  );
  assert.ok(!hostile.html.includes('<script>steal()'));
  assert.ok(hostile.html.includes('\\u003c/script>'));
});

void test('avatar assets render an absolute content-origin image with the matching CSP', () => {
  const avatar = {
    assetId: 'a'.repeat(32),
    alt: 'Portrait',
  };
  const avatarDocument = documentFor({ ...header, avatar: 'circle' });
  const avatarData = { ...data, avatar };
  const validated = validateDocument(avatarDocument, avatarData);
  assert.equal(validated.ok, true);
  if (!validated.ok) return;
  const html = renderToStaticMarkup(
    renderProfile(validated.tree, avatarData, 'https://content.example.test'),
  );
  assert.match(
    html,
    new RegExp('<img[^>]+src="https://content\\.example\\.test/assets/' + avatar.assetId + '"'),
  );
  assert.match(html, /alt="Portrait"/);

  const artifact = assembleDocumentArtifact(
    { ...documentSource, files: { 'profile.json': JSON.stringify(avatarDocument) } },
    avatarData,
    runtimeV2,
    'https://app.example.test',
    'https://content.example.test',
  );
  assert.match(artifact.html, /"assetOrigin":"https:\/\/content\.example\.test"/);
  assert.match(
    artifact.headers['Content-Security-Policy'] ?? '',
    /img-src https:\/\/content\.example\.test/,
  );

  const defaulted = assembleDocumentArtifact(
    {
      ...documentSource,
      files: { 'profile.json': JSON.stringify(documentFor({ ...header, avatar: 'none' })) },
    },
    avatarData,
    runtimeV2,
    'https://app.example.test',
    'https://content.example.test',
  );
  assert.match(defaulted.html, /"kind":"avatar"/);
});

void test('artifact v2 rejects a mismatched document or authoring mode', () => {
  assert.throws(
    () => assembleDocumentArtifact(documentSource, data, runtimeV1, 'https://app.example.test'),
    ContractError,
  );
  assert.throws(
    () =>
      assembleDocumentArtifact(
        { ...documentSource, files: { 'profile.json': '{' } },
        data,
        runtimeV2,
        'https://app.example.test',
      ),
    ContractError,
  );
});

void test('version 1 artifacts keep their v1 contract', () => {
  const artifact = assembleArtifact(
    sourceFixture,
    dataFixture,
    runtimeV1,
    'https://app.example.test',
  );
  assert.equal(artifact.metadata.artifactFormatVersion, VERSIONS.artifact);
  assert.equal(artifact.metadata.sourceSchemaVersion, VERSIONS.source);
  assert.match(artifact.html, /ourspace-section/);
});

void test('the style catalog is synchronized, accessible and valid for empty and rich content', () => {
  const empty = { sections: [], lists: [], facts: [], hasLinks: false, hasAvatar: false };
  const full = {
    sections: ['s', 's2'],
    lists: ['l', 'l2'],
    facts: ['f'],
    hasLinks: true,
    hasAvatar: true,
  };
  assert.equal(new Set(TEMPLATE_IDS).size, TEMPLATE_IDS.length);
  assert.deepEqual([...TEMPLATES.map((template) => template.id)].sort(), [...TEMPLATE_IDS].sort());
  for (const template of TEMPLATES) {
    for (const catalog of [empty, full]) {
      const built = buildTemplateDocument(template, catalog);
      const validation = validateDocument(built);
      assert.equal(
        validation.ok,
        true,
        template.id + ': ' + JSON.stringify(validation.diagnostics),
      );
      assert.deepEqual(
        validation.diagnostics.filter((item) => item.code === 'CONTRAST_LOW'),
        [],
        `${template.id} preset should not ship with contrast warnings`,
      );
      const dividers = [...built.layout.regions.main, ...(built.layout.regions.aside ?? [])].filter(
        (component) => component.type === 'divider',
      );
      if (template.composition.divider) {
        assert.equal(dividers[0]?.type, 'divider');
        if (dividers[0]?.type === 'divider') {
          assert.equal(dividers[0].divider, template.composition.divider.type);
          assert.equal(dividers[0].style?.surface, template.composition.divider.surface);
        }
      }
    }
  }
});

void test('a plan without a theme or density preserves the exact preset', () => {
  const template = getTemplate('christmas-classic');
  assert.ok(template);
  const catalog = { sections: [], lists: [], facts: [], hasLinks: false, hasAvatar: false };
  const built = expandPlan({ template: template.id }, catalog);
  assert.deepEqual(built.theme, template.defaultTheme);
  assert.equal(built.layout.kind, template.composition.layout);
});
