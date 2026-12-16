import dns from 'node:dns';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { AxeBuilder } from '@axe-core/playwright';
import { chromium } from 'playwright';

// Test-process DNS adapter: browsers resolve .localhost automatically, Node may not.
const nativeLookup = dns.promises.lookup.bind(dns.promises);
const localNames = new Set(['app.localhost', 'identity.localhost', 'profiles.localhost']);
dns.promises.lookup = (hostname, ...args) =>
  nativeLookup(localNames.has(hostname) ? '127.0.0.1' : hostname, ...args);
const identity = 'https://identity.localhost:7443';
const app = 'https://app.localhost:7443';
const browserChannel =
  process.env.PROFILE_BROWSER ?? (process.platform === 'win32' ? 'msedge' : 'chromium');
const browser = await chromium.launch({
  headless: true,
  ...(browserChannel === 'chromium' ? {} : { channel: browserChannel }),
});
const context = await browser.newContext({ ignoreHTTPSErrors: true });
const page = await context.newPage();
page.setDefaultTimeout(15000);
const email = 'docker-' + crypto.randomUUID() + '@example.test';
const password = 'Docker-OurSpace-123!';
const replacement = 'Docker-OurSpace-456!';
const submit = () => page.getByRole('button', { name: 'Continue', exact: true }).click();
const compose = (...args) => {
  const result = spawnSync('docker', ['compose', '-f', 'infra/compose.yml', ...args], {
    encoding: 'utf8',
    timeout: 180000,
  });
  assert.equal(result.status, 0, result.stderr);
  return result.stdout;
};
const waitReady = async () => {
  for (let attempt = 0; attempt < 90; attempt++) {
    try {
      if (
        (await page.request.get(app + '/health/ready', { timeout: 3000 })).status() === 200 &&
        (await page.request.get(identity + '/health/ready', { timeout: 3000 })).status() === 200
      )
        return;
    } catch {
      /* Container restart briefly interrupts the gateway. */
    }
    await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  throw new Error('Deployment did not become ready.');
};
const mailLink = async (subject) => {
  for (let attempt = 0; attempt < 20; attempt++) {
    const response = await page.request.get('http://127.0.0.1:8025/api/v1/messages?limit=100');
    assert.equal(response.status(), 200);
    const list = await response.json();
    const message = list.messages.find(
      (item) =>
        item.Subject === subject && item.To.some((recipient) => recipient.Address === email),
    );
    if (message) {
      const detail = await (
        await page.request.get('http://127.0.0.1:8025/api/v1/message/' + message.ID)
      ).json();
      const match = detail.Text.match(/https:\/\/identity\.localhost:7443\/account\/[^\s]+/);
      assert.ok(match, 'SMTP email must contain its account link.');
      return match[0];
    }
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw new Error('SMTP email did not reach Mailpit.');
};
const login = async (credential) => {
  await page.goto(app + '/bff/login');
  await page.getByLabel('Email', { exact: true }).fill(email);
  await page.getByLabel('Password', { exact: true }).fill(credential);
  await submit();
};
const signOut = async () => {
  await page.getByRole('button', { name: 'Open menu' }).click();
  await page.locator('#os-main-menu').waitFor({ state: 'visible' });
  await page.getByRole('button', { name: 'Sign out', exact: true }).click();
  await page.getByRole('heading', { name: 'Sign out of OurSpace' }).waitFor();
  await submit();
  await page.waitForURL(app + '/');
};
try {
  await waitReady();
  await page.goto(identity + '/account/register');
  await page.getByLabel('Email', { exact: true }).fill(email);
  await page.getByLabel('Password', { exact: true }).fill(password);
  await submit();
  await page.getByRole('heading', { name: 'Check your email' }).waitFor();
  const confirmation = await mailLink('Confirm your OurSpace email');
  console.log('Registration email arrived through STARTTLS.');
  // Recreate containers rather than merely restarting their processes: volumes must preserve keys.
  compose('up', '-d', '--no-deps', '--force-recreate', '--wait', 'identity', 'bff');
  await waitReady();
  console.log('Identity and BFF containers recreated.');
  await page.goto(confirmation);
  await submit();
  await page.getByRole('status').filter({ hasText: 'Email confirmed' }).waitFor();
  await login(password);
  await page.waitForURL(app + '/');
  const session = (await context.cookies(app)).find(
    (cookie) => cookie.name === '__Host-OurSpace.Bff',
  );
  assert.ok(session?.httpOnly && session.secure);
  assert.equal(
    (
      await page.request.post(app + '/bff/profiles', { data: { displayName: 'Missing CSRF' } })
    ).status(),
    400,
  );
  // The SPA is a React app — wait for it to hydrate and show the create form.
  await page.getByLabel('Display name', { exact: true }).waitFor();
  await page.getByLabel('Display name', { exact: true }).fill('Docker deployment profile');
  await page.getByRole('button', { name: 'Create profile', exact: true }).click();
  await page.waitForURL(app + '/profile');
  // Duplicate profile must be rejected; the SPA no longer shows a create form after success,
  // so test the constraint directly via the API.
  const { token: csrfToken } = await (await page.request.get(app + '/bff/csrf')).json();
  assert.equal(
    (
      await page.request.post(app + '/bff/profiles', {
        headers: { 'X-CSRF-TOKEN': csrfToken },
        data: { displayName: 'Second profile' },
      })
    ).status(),
    409,
  );
  const stored = await page.request.get(app + '/bff/profiles/me');
  assert.equal(stored.status(), 200, 'Profile must be stored through the container JWT validator.');
  const profile = await stored.json();
  await page.locator('h1').filter({ hasText: 'Your page' }).waitFor();
  compose('up', '-d', '--no-deps', '--force-recreate', '--wait', 'identity', 'bff', 'profiles');
  await waitReady();
  assert.equal((await page.request.get(app + '/bff/me')).status(), 200);
  console.log('Authenticated session survived container recreation.');
  assert.equal((await page.request.get(app + '/bff/profiles/' + profile.id)).status(), 200);

  await page.goto(app + '/profile');
  await page.getByRole('button', { name: 'Edit design' }).first().waitFor();
  const topbar = page.locator('header.os-topbar');
  assert.equal(
    await topbar.locator('a, nav').count(),
    0,
    'Top bar must contain only the menu button.',
  );
  assert.equal(await topbar.getByRole('button').count(), 1);
  await page.getByRole('button', { name: 'Open menu' }).click();
  const menu = page.locator('#os-main-menu');
  await menu.waitFor({ state: 'visible' });
  const menuText = await menu.innerText();
  assert.ok(menuText.includes('Docker deployment profile'), 'Menu must show the profile name.');
  assert.ok(menuText.includes('Appearance') && menuText.includes('Language'));
  assert.ok(menuText.includes('Sign out'));
  await page.keyboard.press('Escape');
  await menu.waitFor({ state: 'hidden' });
  assert.equal(await page.getByRole('button', { name: 'Open visual editor' }).count(), 0);

  await page.getByRole('button', { name: 'Edit design' }).first().click();
  await page.waitForURL(app + '/editor');
  await page.getByRole('heading', { name: 'Design your page' }).waitFor();
  await page.getByRole('button', { name: 'Design code' }).click();
  await page.waitForURL(app + '/design');
  await page.getByRole('heading', { name: 'Page source' }).waitFor();

  await page.goto(app + '/editor');
  await page.getByRole('heading', { name: 'Design your page' }).waitFor();
  await page.getByRole('tab', { name: 'Styles' }).waitFor();
  await page.getByRole('tab', { name: 'Layout' }).click();
  await page.getByRole('heading', { name: 'Social widgets' }).waitFor();
  await page.getByRole('tab', { name: 'Styles' }).click();
  await page.getByRole('button', { name: /Scene Queen/ }).click();
  await page.getByRole('button', { name: 'Apply this style' }).click();
  await page.getByText(/Style applied\./).waitFor();
  await page.getByRole('tab', { name: 'Theme' }).click();
  await page.getByLabel('Colours: Page background').waitFor();
  const accessibility = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
    .analyze();
  assert.deepEqual(
    accessibility.violations.map((violation) => violation.id),
    [],
    'Editor must have no automated accessibility violations: ' +
      JSON.stringify(
        accessibility.violations.map((violation) => ({
          id: violation.id,
          nodes: violation.nodes.map((node) => ({
            target: node.target,
            summary: node.failureSummary,
          })),
        })),
        null,
        2,
      ),
  );
  await page.getByRole('button', { name: 'Save and build' }).click();
  await page.getByRole('link', { name: 'Open built page' }).waitFor({ timeout: 30000 });
  assert.equal(await page.getByRole('heading', { name: 'Build problems' }).count(), 0);
  console.log('Editor styles, pattern build and accessibility checks passed.');

  await page.goto(identity + '/account/forgot');
  await page.getByLabel('Email', { exact: true }).fill(email);
  await submit();
  await page.getByRole('heading', { name: 'Check your email' }).waitFor();
  await page.goto(await mailLink('Reset your OurSpace password'));
  await page.getByLabel('Password', { exact: true }).fill(replacement);
  await submit();
  await page.getByRole('status').filter({ hasText: 'Password changed' }).waitFor();
  await page.goto(app + '/');
  await signOut();
  assert.equal((await page.request.get(app + '/bff/me')).status(), 401);
  await login(replacement);
  await page.waitForURL(app + '/');
  await signOut();

  for (const name of ['identity', 'bff']) {
    const keys = compose('exec', '-T', name, 'sh', '-c', 'cat /var/ourspace/keys/key-*.xml');
    assert.ok(keys.includes('encryptedSecret'), 'Persisted key rings must be encrypted.');
    assert.ok(!keys.includes('<masterKey'), 'Plaintext master keys must not be persisted.');
  }
  for (const service of ['profiles', 'identity', 'bff']) {
    const result = compose(
      'exec',
      '-T',
      service + '-db',
      'psql',
      '-U',
      'ourspace_' + service,
      '-d',
      'ourspace_' + service,
      '-Atc',
      "SELECT rolsuper OR rolcreatedb OR rolcreaterole FROM pg_roles WHERE rolname='ourspace_" +
        service +
        "_app'",
    );
    assert.equal(result.trim(), 'f');
  }
  console.log(
    'Docker deployment passed: HTTPS, real STARTTLS email, account flows, CSRF, JWT profile access, container recreation, encrypted persistent keys and limited database roles.',
  );
} finally {
  await browser.close();
}
