import test from 'node:test';
import assert from 'node:assert/strict';
import { loadPage, reply, settle } from './harness.mjs';

const idle = { state: 'Idle', isActive: false };

test('an unpaired page shows pairing and hides the app', async () => {
    const page = loadPage();
    page.on('GET /api/v1/benchmarks/status', reply(401, null));

    await page.start();

    assert.equal(page.el('pairing-section').classList.contains('hidden'), false);
    assert.equal(page.el('app-nav').classList.contains('hidden'), true);
    assert.equal(page.el('auth-status-text').textContent, page.t('auth.required'));
});

test('an expired credential is forgotten and pairing is shown again', async () => {
    const page = loadPage({ credential: 'expired' });
    page.on('GET /api/v1/benchmarks/status', reply(200, idle));
    await page.start();
    assert.equal(page.el('pairing-section').classList.contains('hidden'), true);

    page.on('GET /api/v1/benchmarks/status', reply(401, null));
    await page.clock.advance(1000);

    assert.equal(page.storedCredential(), null);
    assert.equal(page.el('pairing-section').classList.contains('hidden'), false);
});

test('a missing scope keeps the device paired and names the missing permission', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/benchmarks/status', reply(403, null));
    page.on('GET /api/v1/benchmarks/targets', reply(403, null));

    await page.start();

    assert.equal(page.storedCredential(), 'valid');
    assert.equal(page.el('pairing-section').classList.contains('hidden'), true);
    assert.equal(page.el('target-select').disabled, true);
    assert.equal(page.el('target-count-badge').textContent, page.t('benchmark.permissionRequired'));
});

const calls = {
    'fetchStatus()': 'GET /api/v1/benchmarks/status',
    'loadTargets()': 'GET /api/v1/benchmarks/targets',
    'fetchLibraryItems()': 'GET /api/v1/library',
    'fetchBackgroundApps()': 'GET /api/v1/background-apps',
    'fetchOptimizationState()': 'GET /api/v1/session-optimization',
    'fetchSessionCpuState()': 'GET /api/v1/session-optimization/cpu',
    'fetchTelemetryOnce()': 'GET /api/v1/telemetry',
    'initTelemetryConnection()': 'POST /api/v1/telemetry/ws-ticket',
    'handleToggleHardwareMonitor(true)': 'POST /api/v1/telemetry/hardware-monitor',
    "controlBackgroundApp({ id: 'a' }, 'stop', document.createElement('button'), document.createElement('div'))":
        'POST /api/v1/background-apps/a/stop'
};

for (const [call, route] of Object.entries(calls)) {
    for (const [status, kept] of [[401, null], [403, 'valid']]) {
        test(`${status} from ${route} ${kept ? 'keeps' : 'forgets'} the credential`, async () => {
            const page = loadPage({ credential: 'valid' });
            page.on(route, reply(status, null));

            await page.run(call);
            await settle();

            assert.equal(page.storedCredential(), kept);
        });
    }
}

test('an expired credential found by the library asks to pair again, also in Polish', async () => {
    const page = loadPage({ credential: 'valid', local: { companion_language: 'pl' } });
    page.on('GET /api/v1/library', reply(401, null));

    await page.run('fetchLibraryItems()');

    assert.equal(page.el('auth-status-text').textContent, page.t('auth.required'));
});

test('pairing stores the credential, sends it afterwards and unlocks the app', async () => {
    const page = loadPage();
    page.on('GET /api/v1/benchmarks/status', reply(401, null));
    await page.start();
    page.on('POST /api/v1/pairing/request', reply(200, { credential: 'new-credential' }));
    page.on('GET /api/v1/benchmarks/status', reply(200, idle));
    page.el('pairing-token').value = '  one-time  ';

    await page.el('pairing-form').fire('submit');
    await settle();

    assert.deepEqual(page.sent('POST /api/v1/pairing/request')[0].body,
        { pairingToken: 'one-time', displayName: 'Companion Client' });
    assert.equal(page.storedCredential(), 'new-credential');
    assert.equal(page.el('pairing-section').classList.contains('hidden'), true);
    assert.equal(page.sent('GET /api/v1/benchmarks/history').at(-1).headers.Authorization, 'Bearer new-credential');
});

for (const [language, expected] of [['en', () => 'Token expired.'], ['pl', page => page.t('pairing.failedStatus').replace('{status}', '400')]]) {
    test(`a rejected pairing is explained without leaking English into ${language}`, async () => {
        const page = loadPage({ local: { companion_language: language } });
        page.on('POST /api/v1/pairing/request', reply(400, { message: 'Token expired.' }));
        page.el('pairing-token').value = 'stale';
        await page.start();

        await page.el('pairing-form').fire('submit');

        assert.equal(page.el('pairing-error').textContent, expected(page));
        assert.equal(page.el('pairing-error').classList.contains('hidden'), false);
        assert.equal(page.el('btn-pair').disabled, false);
        assert.equal(page.storedCredential(), null);
    });
}

test('a pairing token in the URL is prefilled and removed from the address bar', async () => {
    const page = loadPage({ hash: '#v=1&t=secret%20token' });

    await page.start();

    assert.equal(page.el('pairing-token').value, 'secret token');
    assert.deepEqual(page.historyUrls, ['/']);
});

test('a legacy session credential moves to persistent storage once', () => {
    const page = loadPage({ session: { companion_credential: 'legacy' } });

    assert.equal(page.run('getStoredCredential()'), 'legacy');
    assert.equal(page.storedCredential(), 'legacy');
    assert.equal(page.run("sessionStorage.getItem('companion_credential')"), null);
});

test('unpairing forgets the credential and stops live updates', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/benchmarks/status', reply(200, idle));
    page.on('POST /api/v1/telemetry/ws-ticket', reply(200, { ticket: 'abc' }));
    await page.start();

    await page.el('btn-unpair-device').fire('click');

    assert.equal(page.storedCredential(), null);
    assert.equal(page.sockets[0].closed, true);
    assert.equal(page.el('pairing-section').classList.contains('hidden'), false);
});
