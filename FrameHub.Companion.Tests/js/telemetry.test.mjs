import test from 'node:test';
import assert from 'node:assert/strict';
import { deferred, loadPage, reply, settle } from './harness.mjs';

const snapshot = fps => ({
    currentGame: { isRunning: true, displayName: 'Game <img src=x>' },
    livePerformance: { currentFps: fps, currentFrametimeMs: 8.25 }
});

async function connectedPage() {
    const page = loadPage({ credential: 'valid' });
    page.on('POST /api/v1/telemetry/ws-ticket', reply(200, { ticket: 'abc' }));
    await page.run('initTelemetryConnection()');
    return page;
}

test('the ticket travels as a subprotocol, never in the socket URL', async () => {
    const page = await connectedPage();

    assert.equal(page.sockets[0].url, 'ws://companion.test/api/v1/telemetry/ws');
    assert.deepEqual([...page.sockets[0].protocols], ['framehub.v1', 'ticket.abc']);
});

test('a socket message is rendered as text and goes stale after a silent period', async () => {
    const page = await connectedPage();
    page.sockets[0].open();

    page.sockets[0].receive(snapshot(119.96));

    assert.equal(page.el('live-fps').textContent, '120.0');
    assert.equal(page.el('live-game-name').textContent, 'Game <img src=x>');
    await page.clock.advance(3500);
    assert.equal(page.el('live-fps').textContent, '--');
    assert.equal(page.el('live-game-name').textContent, page.t('home.noGame'));
});

test('a dropped socket falls back to polling and reconnects', async () => {
    const page = await connectedPage();
    page.on('GET /api/v1/telemetry', reply(200, snapshot(60)));
    page.sockets[0].open();

    page.sockets[0].close();
    await settle();

    assert.equal(page.el('live-fps').textContent, '60.0');
    assert.deepEqual(page.clock.intervals, [1000]);
    await page.clock.advance(3000);
    assert.equal(page.sockets.length, 2);
    page.sockets[1].open();
    assert.deepEqual(page.clock.intervals, []);
});

test('a forbidden ticket backs off for 30 seconds instead of hammering', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('POST /api/v1/telemetry/ws-ticket', reply(403, null));
    await page.run('initTelemetryConnection()');

    await page.clock.advance(29_000);
    assert.equal(page.sent('POST /api/v1/telemetry/ws-ticket').length, 1);

    await page.clock.advance(1000);
    assert.equal(page.sent('POST /api/v1/telemetry/ws-ticket').length, 2);
});

test('a ticket answered after teardown opens no socket', async () => {
    const page = loadPage({ credential: 'valid' });
    const ticket = deferred();
    page.on('POST /api/v1/telemetry/ws-ticket', () => ticket.promise);
    const connecting = page.run('initTelemetryConnection()');

    page.run('teardownTelemetryConnection(true)');
    ticket.resolve(reply(200, { ticket: 'late' }));
    await connecting;

    assert.equal(page.sockets.length, 0);
    assert.deepEqual(page.clock.intervals, []);
});

test('a poll answered after the credential changed is ignored', async () => {
    const page = loadPage({ credential: 'old' });
    const response = deferred();
    page.on('GET /api/v1/telemetry', () => response.promise);
    const polling = page.run('fetchTelemetryOnce()');

    page.run("setStoredCredential('new')");
    response.resolve(reply(401, null));
    await polling;

    assert.equal(page.storedCredential(), 'new');
});

test('unloading the page closes the socket and clears every interval', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/benchmarks/status', reply(200, { state: 'Idle' }));
    page.on('POST /api/v1/telemetry/ws-ticket', reply(200, { ticket: 'abc' }));
    await page.start();
    assert.deepEqual(page.clock.intervals, [1000, 4000]);

    await page.unload();

    assert.equal(page.sockets[0].closed, true);
    assert.deepEqual(page.clock.intervals, []);
});

test('a running benchmark hides live frame metrics', async () => {
    const page = await connectedPage();
    page.run("currentStatus = { state: 'Capturing', isActive: true }");
    page.sockets[0].open();

    page.sockets[0].receive(snapshot(100));

    assert.equal(page.el('live-fps').textContent, '--');
    assert.equal(page.el('benchmark-active-notice').classList.contains('hidden'), false);
});

test('a disabled hardware monitor shows the notice instead of values', async () => {
    const page = await connectedPage();
    page.sockets[0].open();

    page.sockets[0].receive({ hardwareMonitor: { enabled: false }, hardware: { cpuUtilizationPercent: 50 } });

    assert.equal(page.el('hw-disabled-notice').classList.contains('hidden'), false);
    assert.equal(page.el('hw-grid-container').classList.contains('hidden'), true);
    assert.equal(page.el('hw-cpu-load').textContent, '--');
});
