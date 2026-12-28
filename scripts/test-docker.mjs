import dns from 'node:dns';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { AxeBuilder } from '@axe-core/playwright';
import { chromium } from 'playwright';

// Test-process DNS adapter: browsers resolve .localhost automatically, Node may not.
const nativeLookup = dns.promises.lookup.bind(dns.promises);
const localNames = new Set([
  'app.localhost',
  'identity.localhost',
  'profiles.localhost',
  'social-graph.localhost',
  'content-api.localhost',
]);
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
        (await page.request.get(identity + '/health/ready', { timeout: 3000 })).status() === 200 &&
        (
          await page.request.get('https://social-graph.localhost:7443/health/ready', {
            timeout: 3000,
          })
        ).status() === 200 &&
        (
          await page.request.get('https://content-api.localhost:7443/health/ready', {
            timeout: 3000,
          })
        ).status() === 200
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
const sqlScalar = (service, sql) => {
  const database = 'ourspace_' + (service === 'social-graph' ? 'social_graph' : service);
  return compose(
    'exec',
    '-T',
    service + '-db',
    'psql',
    '-U',
    database,
    '-d',
    database,
    '-Atc',
    sql,
  ).trim();
};
const waitForSql = async (service, sql, expected) => {
  for (let attempt = 0; attempt < 60; attempt++) {
    if (sqlScalar(service, sql) === expected) return;
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error('Timed out waiting for SQL result in ' + service + ': ' + expected);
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
  assert.ok(menuText.includes('Friends'));
  assert.ok(menuText.includes('Delete account'));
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
  const latestList = await (
    await page.request.get(app + `/bff/profiles/${profile.id}/revisions?limit=1`)
  ).json();
  assert.equal(latestList.items.length, 1);
  const savedRevision = await (
    await page.request.get(app + `/bff/profiles/${profile.id}/revisions/${latestList.items[0].id}`)
  ).json();
  const savedDocument = JSON.parse(savedRevision.source.files['profile.json']);
  assert.equal(savedDocument.theme.palette.accent, '#ff2d95');
  assert.equal(savedDocument.theme.background.kind, 'pattern');
  assert.equal(savedDocument.theme.background.pattern, 'checker');
  await page.goto(app + '/editor');
  await page.getByRole('heading', { name: 'Design your page' }).waitFor();
  await page.getByRole('tab', { name: 'Styles' }).click();
  assert.equal(
    await page.getByRole('button', { name: /Scene Queen/ }).getAttribute('aria-pressed'),
    'true',
    'Reloaded editor must show the persisted style as selected.',
  );
  await page.getByRole('tab', { name: 'Theme' }).click();
  assert.equal(await page.getByLabel('Colours: Accent').inputValue(), '#ff2d95');
  console.log('Editor styles, pattern build, persistence and accessibility checks passed.');

  // Social graph through the trusted UI, BFF, Identity live eligibility and social-graph outbox/RabbitMQ.
  const socialTarget = crypto.randomUUID();
  const targetEmail = 'social-target-' + socialTarget + '@example.test';
  const targetProfile = crypto.randomUUID();
  const targetShort = socialTarget.slice(0, 8);
  const targetDisplay = 'Social Target ' + targetShort;
  const targetHandle = 'social-' + targetShort;
  compose(
    'exec',
    '-T',
    'identity-db',
    'psql',
    '-U',
    'ourspace_identity',
    '-d',
    'ourspace_identity',
    '-v',
    'ON_ERROR_STOP=1',
    '-c',
    'INSERT INTO "AspNetUsers" ("Id","UserName","NormalizedUserName","Email","NormalizedEmail","EmailConfirmed","SecurityStamp","ConcurrencyStamp","PhoneNumberConfirmed","TwoFactorEnabled","LockoutEnabled","AccessFailedCount","Status","AccountVersion") VALUES ' +
      "('" +
      socialTarget +
      "','" +
      targetEmail +
      "','" +
      targetEmail.toUpperCase() +
      "','" +
      targetEmail +
      "','" +
      targetEmail.toUpperCase() +
      "',true,'social-target-stamp','social-target-concurrency',false,false,false,0,'Active',1);",
  );
  compose(
    'exec',
    '-T',
    'profiles-db',
    'psql',
    '-U',
    'ourspace_profiles',
    '-d',
    'ourspace_profiles',
    '-v',
    'ON_ERROR_STOP=1',
    '-c',
    'INSERT INTO "Profiles" ("Id","OwnerId","DisplayName","Bio","Handle","Content","ContentVersion","CreatedAt","IsArchived") VALUES ' +
      "('" +
      targetProfile +
      "','" +
      socialTarget +
      "','" +
      targetDisplay +
      "','','" +
      targetHandle +
      "',NULL,1,now(),false);",
  );
  await page.goto(app + '/friends');
  await page.getByRole('heading', { name: 'Friends', exact: true }).waitFor();
  const searchInput = page.locator('#people-search');
  await Promise.all([
    page.waitForResponse((response) =>
      response.url().includes('/bff/profiles/search?q=' + encodeURIComponent('@' + targetHandle)),
    ),
    searchInput.fill('@' + targetHandle),
  ]);
  await page.getByText(targetDisplay, { exact: true }).first().waitFor();
  await Promise.all([
    page.waitForResponse((response) =>
      response.url().includes('/bff/profiles/search?q=' + encodeURIComponent(targetDisplay)),
    ),
    searchInput.fill(targetDisplay),
  ]);
  await page.getByText(targetDisplay, { exact: true }).first().waitFor();
  await page.getByRole('button', { name: 'Add friend', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Friend request sent.' }).waitFor();
  await page.getByText(targetDisplay, { exact: true }).first().waitFor();
  assert.equal(
    sqlScalar(
      'social-graph',
      `SELECT count(*)::text FROM "FriendRequests" WHERE "AddresseeId" = '${socialTarget}';`,
    ),
    '1',
  );
  await waitForSql(
    'social-graph',
    `SELECT "ProcessedAt" IS NOT NULL FROM "GraphOutboxMessages" WHERE "EventType" = 'social-graph.friend-request-created.v1' AND ("Payload"->>'addresseeId') = '${socialTarget}';`,
    't',
  );
  const exchanges = compose('exec', '-T', 'rabbitmq', 'rabbitmqctl', 'list_exchanges', 'name');
  assert.match(exchanges, /^ourspace\.social-graph$/m);
  const outgoingPanel = page
    .locator('section')
    .filter({ has: page.getByRole('heading', { name: 'Outgoing requests' }) });
  await outgoingPanel.getByRole('button', { name: 'Cancel', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Friend request cancelled.' }).waitFor();
  assert.equal(
    sqlScalar(
      'social-graph',
      `SELECT count(*)::text FROM "FriendRequests" WHERE "AddresseeId" = '${socialTarget}' AND "Status" = 'pending';`,
    ),
    '0',
  );
  const searchPanel = page
    .locator('section')
    .filter({ has: page.getByRole('heading', { name: 'Find people' }) });
  const targetRow = searchPanel.locator('li').filter({ hasText: targetDisplay });
  await targetRow.getByRole('button', { name: 'Block', exact: true }).click();
  await targetRow.getByRole('button', { name: 'Confirm', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Account blocked.' }).waitFor();
  assert.equal(
    sqlScalar(
      'social-graph',
      `SELECT count(*)::text FROM "UserBlocks" WHERE "BlockedId" = '${socialTarget}';`,
    ),
    '1',
  );
  const blocksPanel = page
    .locator('section')
    .filter({ has: page.getByRole('heading', { name: 'Blocked accounts' }) });
  await blocksPanel.getByText(targetDisplay, { exact: true }).waitFor();
  await blocksPanel.getByRole('button', { name: 'Unblock', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Account unblocked.' }).waitFor();
  assert.equal(
    sqlScalar(
      'social-graph',
      `SELECT count(*)::text FROM "UserBlocks" WHERE "BlockedId" = '${socialTarget}';`,
    ),
    '0',
  );
  console.log('Social graph search/UI, BFF routes, live eligibility and outbox dispatch passed.');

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
  await page.waitForURL(app + '/profile', { timeout: 15000 });
  await page.getByRole('button', { name: 'Open menu' }).waitFor();
  await signOut();

  // RabbitMQ TLS listeners, least-privilege credentials, topology and live event propagation.
  const listeners = compose('exec', '-T', 'rabbitmq', 'rabbitmq-diagnostics', '-q', 'listeners');
  assert.match(listeners, /port: 5671, protocol: amqp\/ssl/);
  assert.ok(!/port: 5672, protocol: amqp/.test(listeners), 'plain AMQP must be disabled');
  const queueList = compose(
    'exec',
    '-T',
    'rabbitmq',
    'rabbitmqctl',
    'list_queues',
    'name',
    'consumers',
  );
  for (const queue of ['ourspace.profiles.account-lifecycle', 'ourspace.bff.account-lifecycle']) {
    assert.match(queueList, new RegExp('^' + queue.replaceAll('.', '\\.') + '\\s+1$', 'm'));
  }
  const permissions = compose(
    'exec',
    '-T',
    'rabbitmq',
    'rabbitmqctl',
    'list_permissions',
    '-p',
    '/',
  );
  assert.ok(
    permissions.includes('ourspace_identity_pub\t^$\t^ourspace\\.account-lifecycle$\t^$'),
    'Identity publisher must only write the account lifecycle exchange',
  );
  for (const consumer of ['ourspace_profiles_consumer', 'ourspace_bff_consumer']) {
    assert.ok(
      permissions.includes(consumer + '\t^$\t^(?:'),
      consumer + ' must not be able to configure resources',
    );
  }
  assert.ok(
    permissions.includes('ourspace_social_graph_pub\t^$\t^ourspace\\.social-graph$\t^$'),
    'Social-graph publisher must only write the social-graph exchange',
  );
  assert.ok(
    permissions.includes('ourspace_content_pub\t^$\t^ourspace\\.content$\t^$'),
    'Content publisher must only write the content exchange',
  );
  const brokerAdmin = JSON.parse(readFileSync('.local/deployment/broker-admin.json', 'utf8'));
  for (const file of [
    'identity.json',
    'profiles.json',
    'bff.json',
    'social-graph.json',
    'content.json',
  ]) {
    const settings = readFileSync('.local/deployment/' + file, 'utf8');
    assert.ok(
      !settings.includes(brokerAdmin.Password),
      file + ' must not contain broker admin credentials',
    );
  }
  const lifecycleAccount = crypto.randomUUID();
  const lifecycleEvent = crypto.randomUUID();
  compose(
    'exec',
    '-T',
    'identity-db',
    'psql',
    '-U',
    'ourspace_identity',
    '-d',
    'ourspace_identity',
    '-v',
    'ON_ERROR_STOP=1',
    '-c',
    'INSERT INTO "IdentityOutboxMessages" ("EventId","EventType","SchemaVersion","Producer","AccountId","AccountVersion","OccurredAt","CorrelationId","Payload","AttemptCount") ' +
      "VALUES ('" +
      lifecycleEvent +
      "','identity.account-status-changed.v1',1,'identity','" +
      lifecycleAccount +
      "',2,now(),'docker-test','{\"status\":\"Active\"}',0);",
  );
  let propagated = false;
  for (let attempt = 0; attempt < 60 && !propagated; attempt++) {
    const profilesStatus = compose(
      'exec',
      '-T',
      'profiles-db',
      'psql',
      '-U',
      'ourspace_profiles',
      '-d',
      'ourspace_profiles',
      '-Atc',
      'SELECT "Status" || \'|\' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = \'' +
        lifecycleAccount +
        "';",
    ).trim();
    const bffStatus = compose(
      'exec',
      '-T',
      'bff-db',
      'psql',
      '-U',
      'ourspace_bff',
      '-d',
      'ourspace_bff',
      '-Atc',
      'SELECT "Status" || \'|\' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = \'' +
        lifecycleAccount +
        "';",
    ).trim();
    const outboxState = compose(
      'exec',
      '-T',
      'identity-db',
      'psql',
      '-U',
      'ourspace_identity',
      '-d',
      'ourspace_identity',
      '-Atc',
      'SELECT "ProcessedAt" IS NOT NULL FROM "IdentityOutboxMessages" WHERE "EventId" = \'' +
        lifecycleEvent +
        "';",
    ).trim();
    propagated = profilesStatus === 'Active|2' && bffStatus === 'Active|2' && outboxState === 't';
    if (!propagated) await new Promise((resolve) => setTimeout(resolve, 250));
  }
  assert.ok(
    propagated,
    'Account lifecycle event must propagate through RabbitMQ to both consumers',
  );
  console.log(
    'RabbitMQ TLS, least-privilege permissions, queues and live consumer projection passed.',
  );

  // Real operator commands and password-confirmed self-service deletion.
  await login(replacement);
  await page.waitForURL(app + '/profile');
  const operatorUserId = (await (await page.request.get(app + '/bff/me')).json()).userId;
  const incomingRequestId = crypto.randomUUID();
  const [pairLow, pairHigh] =
    socialTarget < operatorUserId ? [socialTarget, operatorUserId] : [operatorUserId, socialTarget];
  compose(
    'exec',
    '-T',
    'social-graph-db',
    'psql',
    '-U',
    'ourspace_social_graph',
    '-d',
    'ourspace_social_graph',
    '-v',
    'ON_ERROR_STOP=1',
    '-c',
    'INSERT INTO "FriendRequests" ("Id","RequesterId","AddresseeId","UserLowId","UserHighId","Status","CreatedAt") VALUES ' +
      "('" +
      incomingRequestId +
      "','" +
      socialTarget +
      "','" +
      operatorUserId +
      "','" +
      pairLow +
      "','" +
      pairHigh +
      "','pending',now());",
  );
  await page.goto(app + '/friends');
  await page.getByRole('heading', { name: 'Friends', exact: true }).waitFor();
  await page.getByRole('button', { name: 'Open menu' }).click();
  const friendsLink = page.locator('aside[aria-label="Account menu"] a[href="/friends"]');
  await friendsLink.locator('.os-drawer-badge').waitFor();
  assert.equal(await friendsLink.locator('.os-drawer-badge').textContent(), '1');
  assert.equal(
    await friendsLink.locator('.os-drawer-badge').getAttribute('aria-label'),
    'Pending friend requests: 1',
  );
  await page.keyboard.press('Escape');
  const incomingPanel = page
    .locator('section')
    .filter({ has: page.getByRole('heading', { name: 'Incoming requests' }) });
  await incomingPanel.getByText(targetDisplay, { exact: true }).waitFor();
  await incomingPanel.getByRole('button', { name: 'Accept', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Friend request accepted.' }).waitFor();
  assert.equal(await friendsLink.locator('.os-drawer-badge').count(), 0);
  const friendsPanel = page
    .locator('section')
    .filter({ has: page.getByRole('heading', { name: 'Your friends' }) });
  const friendRow = friendsPanel.locator('li').filter({ hasText: targetDisplay });
  await friendRow.getByRole('button', { name: 'Remove', exact: true }).click();
  await friendRow.getByRole('button', { name: 'Confirm', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Friendship removed.' }).waitFor();
  console.log('Incoming request badge, accept and remove friend UI flows passed.');
  const operatorSession = (await context.cookies(app)).find(
    (cookie) => cookie.name === '__Host-OurSpace.Bff',
  );
  assert.ok(operatorSession);
  const operatorRun = (...args) => compose('run', '--rm', '--no-deps', 'identity', ...args);
  const suspended = operatorRun(
    '--suspend-account',
    operatorUserId,
    '--expected-version',
    '1',
    '--correlation-id',
    'docker-suspend',
  );
  assert.match(suspended, /status=Suspended version=2 changed=true/);
  assert.equal((await page.request.get(app + '/bff/me')).status(), 401);
  const suspendedReplay = await browser.newContext({ ignoreHTTPSErrors: true });
  await suspendedReplay.addCookies([operatorSession]);
  assert.equal((await suspendedReplay.request.get(app + '/bff/me')).status(), 401);
  await suspendedReplay.close();
  await waitForSql(
    'profiles',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'Suspended|2',
  );
  await waitForSql(
    'bff',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'Suspended|2',
  );
  const reactivated = operatorRun(
    '--reactivate-account',
    operatorUserId,
    '--expected-version',
    '2',
    '--correlation-id',
    'docker-reactivate',
  );
  assert.match(reactivated, /status=Active version=3 changed=true/);
  const reactivatedReplay = await browser.newContext({ ignoreHTTPSErrors: true });
  await reactivatedReplay.addCookies([operatorSession]);
  assert.equal((await reactivatedReplay.request.get(app + '/bff/me')).status(), 401);
  await reactivatedReplay.close();
  await waitForSql(
    'profiles',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'Active|3',
  );
  await waitForSql(
    'bff',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'Active|3',
  );

  await context.clearCookies();
  await login(replacement);
  await page.waitForURL(app + '/profile');
  const deletionSession = (await context.cookies(app)).find(
    (cookie) => cookie.name === '__Host-OurSpace.Bff',
  );
  assert.ok(deletionSession);
  await page.goto(app + '/profile');
  await page.getByRole('button', { name: 'Open menu' }).click();
  await menu.waitFor({ state: 'visible' });
  await menu.getByRole('link', { name: 'Delete account' }).click();
  await page.getByRole('heading', { name: 'Delete account' }).waitFor();
  assert.ok(page.url().startsWith(identity + '/account/delete'), page.url());
  await page.getByLabel('Password', { exact: true }).fill('Wrong-password-123!');
  await page.getByRole('button', { name: 'Request deletion', exact: true }).click();
  await page.getByRole('status').filter({ hasText: 'Password confirmation failed' }).waitFor();
  await page.getByLabel('Password', { exact: true }).fill(replacement);
  await page.getByRole('button', { name: 'Request deletion', exact: true }).click();
  await page.getByRole('heading', { name: 'Account deletion requested' }).waitFor();
  assert.equal((await page.request.get(app + '/bff/me')).status(), 401);
  const deletedReplay = await browser.newContext({ ignoreHTTPSErrors: true });
  await deletedReplay.addCookies([deletionSession]);
  assert.equal((await deletedReplay.request.get(app + '/bff/me')).status(), 401);
  await deletedReplay.close();
  await waitForSql(
    'profiles',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'DeletionRequested|4',
  );
  await waitForSql(
    'bff',
    `SELECT "Status" || '|' || "Version" FROM "AccountStatusProjections" WHERE "AccountId" = '${operatorUserId}';`,
    'DeletionRequested|4',
  );
  await waitForSql(
    'identity',
    `SELECT count(*)::text FROM "IdentityOutboxMessages" WHERE "AccountId" = '${operatorUserId}' AND "ProcessedAt" IS NOT NULL;`,
    '3',
  );
  console.log('Operator commands and password-confirmed self-service deletion passed.');

  for (const name of ['identity', 'bff']) {
    const keys = compose('exec', '-T', name, 'sh', '-c', 'cat /var/ourspace/keys/key-*.xml');
    assert.ok(keys.includes('encryptedSecret'), 'Persisted key rings must be encrypted.');
    assert.ok(!keys.includes('<masterKey'), 'Plaintext master keys must not be persisted.');
  }
  for (const [service, roleSuffix] of [
    ['profiles', 'profiles'],
    ['identity', 'identity'],
    ['bff', 'bff'],
    ['social-graph', 'social_graph'],
    ['content', 'content'],
  ]) {
    const result = compose(
      'exec',
      '-T',
      service + '-db',
      'psql',
      '-U',
      'ourspace_' + roleSuffix,
      '-d',
      'ourspace_' + roleSuffix,
      '-Atc',
      "SELECT rolsuper OR rolcreatedb OR rolcreaterole FROM pg_roles WHERE rolname='ourspace_" +
        roleSuffix +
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
