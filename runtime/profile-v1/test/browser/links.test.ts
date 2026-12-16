import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import type { Server } from 'node:http';
import { chromium } from 'playwright';
import { VERSIONS } from '../../../contracts/src/policy.js';
import { assembleDocumentArtifact } from '../../../artifacts/src/assemble.js';
import type { ProfileArtifact } from '../../../artifacts/src/assemble.js';
import { buildTemplateDocument, getTemplate } from '../../../document/src/templates.js';
import { buildRuntimeV2 } from '../../runtime.js';

function listen(server: Server): Promise<string> {
  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const address = server.address();
      if (!address || typeof address === 'string') {
        reject(new Error('Missing local address'));
        return;
      }
      resolve('http://127.0.0.1:' + String(address.port));
    });
  });
}

function close(server: Server): Promise<void> {
  server.closeAllConnections();
  return new Promise((resolve, reject) =>
    server.close((error) => (error ? reject(error) : resolve())),
  );
}

void test(
  'document links open a sandboxed popup without a referrer',
  { timeout: 60000 },
  async () => {
    const runtimeV2 = await buildRuntimeV2();
    const template = getTemplate('minimal');
    assert.ok(template);
    const content = {
      schemaVersion: VERSIONS.dataV2,
      displayName: 'Alex',
      tagline: '',
      mood: '',
      bio: 'A profile with an external link.',
      sections: [],
      lists: [],
      facts: [],
      links: [{ id: 'blog', label: 'Photo notes', url: 'https://example.test/notes' }],
      avatar: null,
    };
    const document = buildTemplateDocument(
      template,
      { sections: [], lists: [], facts: [], hasLinks: true, hasAvatar: false },
      template.defaultTheme,
    );
    const source = {
      manifest: {
        schemaVersion: VERSIONS.sourceV2,
        runtimeVersion: VERSIONS.runtimeV2,
        policyVersion: VERSIONS.policyV2,
        entryPoint: 'profile.json',
        authoring: 'document',
      },
      files: { 'profile.json': JSON.stringify(document) },
    };
    const requests: { url: string; referer?: string }[] = [];
    let artifact: ProfileArtifact | undefined;
    const contentServer = createServer((request, response) => {
      if (request.url !== '/profile' || !artifact) {
        response.writeHead(404);
        response.end();
        return;
      }
      response.writeHead(200, artifact.headers);
      response.end(artifact.html);
    });
    const appServer = createServer((_request, response) => {
      response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      response.end(
        '<!doctype html><html lang="en"><head><title>Link preview</title></head><body>' +
          '<iframe title="Profile" sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox" style="width:100%;height:700px;border:0" src="' +
          contentOrigin +
          '/profile"></iframe></body></html>',
      );
    });
    let contentOrigin = '';
    let appOrigin = '';
    const channel =
      process.env['PROFILE_BROWSER'] ?? (process.platform === 'win32' ? 'msedge' : 'chromium');
    let browser: Awaited<ReturnType<typeof chromium.launch>> | undefined;
    try {
      contentOrigin = await listen(contentServer);
      appOrigin = await listen(appServer);
      artifact = assembleDocumentArtifact(source, content, runtimeV2, appOrigin);
      browser = await chromium.launch({
        headless: true,
        ...(channel === 'chromium' ? {} : { channel }),
      });
      const context = await browser.newContext();
      await context.route('https://example.test/**', (route) => {
        requests.push({
          url: route.request().url(),
          ...(route.request().headers()['referer']
            ? { referer: route.request().headers()['referer'] }
            : {}),
        });
        return route.fulfill({ status: 200, contentType: 'text/html', body: '<h1>Notes</h1>' });
      });
      const page = await context.newPage();
      await page.goto(appOrigin);
      const frame = page
        .frames()
        .find((candidate) => candidate.url() === contentOrigin + '/profile');
      assert.ok(frame);
      const link = frame.getByRole('link', { name: /Photo notes \(example\.test\)/ });
      await link.waitFor();
      const popupPromise = context.waitForEvent('page');
      await link.click();
      const popup = await popupPromise;
      await popup.waitForLoadState('domcontentloaded');
      assert.equal(popup.url(), 'https://example.test/notes');
      assert.equal(await popup.getByRole('heading').textContent(), 'Notes');
      assert.equal(requests[0]?.url, 'https://example.test/notes');
      assert.equal(requests[0]?.referer, undefined);
    } finally {
      await browser?.close();
      await Promise.all([
        contentServer.listening ? close(contentServer) : Promise.resolve(),
        appServer.listening ? close(appServer) : Promise.resolve(),
      ]);
    }
  },
);
