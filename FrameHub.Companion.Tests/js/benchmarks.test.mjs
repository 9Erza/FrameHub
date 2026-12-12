import test from 'node:test';
import assert from 'node:assert/strict';
import { deferred, loadPage, reply, settle } from './harness.mjs';

const session = id => ({ sessionId: id, gameDisplayName: `<b>${id}</b>`, status: 'Completed', durationSeconds: 30, averageFps: 144.44, capturedAtUtc: '2026-01-02T03:04:05Z' });

function page() {
    const loaded = loadPage({ credential: 'valid' });
    loaded.on('GET /api/v1/benchmarks/targets', reply(200, [{ targetId: 't1', displayName: 'Game' }]));
    return loaded;
}

test('a missing scope replaces stale targets with a permission state', async () => {
    const p = page();
    await p.run('loadTargets()');
    p.on('GET /api/v1/benchmarks/targets', reply(403, null));

    await p.run('loadTargets()');

    const select = p.el('target-select');
    assert.deepEqual(select.children.map(option => [option.value, option.textContent]),
        [['', p.t('benchmark.targetsPermissionRequired')]]);
    assert.equal(select.disabled, true);
    assert.equal(p.el('target-count-badge').textContent, p.t('benchmark.permissionRequired'));
});

test('no running games is its own state, distinct from a missing scope', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/targets', reply(200, []));

    await p.run('loadTargets()');

    assert.equal(p.el('target-select').children[0].textContent, p.t('benchmark.noTargets'));
    assert.equal(p.el('target-count-badge').textContent, `0 ${p.t('benchmark.targetsAvailable')}`);
});

test('a chart reports how many points it draws', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history/s1/chart', reply(200, { points: [
        { elapsedSeconds: 0, frameTimeMs: 8 }, { elapsedSeconds: 1, frameTimeMs: 16 }
    ] }));

    await p.run("fetchSessionChart('s1')");

    assert.equal(p.el('chart-point-count').textContent, `2 ${p.t('result.chartPoints')}`);
});

test('buttons follow the server state', async () => {
    const p = page();
    await p.run('loadTargets()');

    p.run("renderStatus({ state: 'Capturing', isActive: true, elapsedSeconds: 15 })");
    assert.equal(p.el('btn-start').disabled, true);
    assert.equal(p.el('btn-stop').disabled, false);
    assert.equal(p.el('status-elapsed').textContent, '15.0s');

    p.run("renderStatus({ state: 'Idle', isActive: false })");
    assert.equal(p.el('btn-start').disabled, false);
    assert.equal(p.el('btn-stop').disabled, true);
});

test('start sends the chosen options and reports a conflicting capture', async () => {
    const p = page();
    await p.run('loadTargets()');
    p.el('duration-select').value = '30';
    p.el('countdown-select').value = '5';
    p.on('POST /api/v1/benchmarks/start', reply(409, null));

    await p.run('handleStart()');

    assert.deepEqual(p.sent('POST /api/v1/benchmarks/start')[0].body, { targetId: 't1', durationSeconds: 30, countdownSeconds: 5 });
    assert.equal(p.el('global-error').classList.contains('hidden'), false);
});

test('a completed capture loads its result exactly once', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history', reply(200, { sessions: [session('s1')] }));
    p.on('GET /api/v1/benchmarks/history/s1', reply(200, { sessionId: 's1', averageFps: 101.25, gameDisplayName: 'Game' }));

    p.run("renderStatus({ state: 'Completed' })");
    await settle();
    p.run("renderStatus({ state: 'Completed' })");
    await settle();

    assert.equal(p.sent('GET /api/v1/benchmarks/history/s1').length, 1);
    assert.equal(p.el('res-avg-fps').textContent, '101.3');
    assert.equal(p.el('result-section').classList.contains('hidden'), false);
});

test('an overlapping status poll is skipped', async () => {
    const p = page();
    const response = deferred();
    p.on('GET /api/v1/benchmarks/status', () => response.promise);

    const first = p.run('fetchStatus()');
    await p.run('fetchStatus()');
    response.resolve(reply(503, null));
    await first;

    assert.equal(p.sent('GET /api/v1/benchmarks/status').length, 1);
    assert.equal(p.el('global-error').textContent, p.t('errors.serviceUnavailable'));
});

test('history renders server text as text and limits comparison to two sessions', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history', reply(200, { sessions: ['a', 'b', 'c'].map(session) }));

    await p.run('fetchHistory()');

    const rows = p.el('history-table-body').children;
    assert.equal(rows.length, 3);
    assert.equal(rows[0].children[1].textContent, '<b>a</b>');
    for (const row of rows) {
        const checkbox = row.children[0].children[0];
        checkbox.checked = true;
        await checkbox.fire('change');
    }
    assert.equal(rows[2].children[0].children[0].checked, false);
    assert.equal(p.el('btn-compare-sessions').disabled, false);
});

test('an empty history shows the empty state', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history', reply(200, { sessions: [] }));

    await p.run('fetchHistory()');

    assert.match(p.el('history-table-body').innerHTML, new RegExp(p.t('history.noSessions')));
});

test('comparison labels direction by whether higher or lower is better', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history/compare', reply(200, { metrics: [
        { key: 'average_fps', sessionA: 100, sessionB: 110, delta: 10, percentageDelta: 10, direction: 'HigherIsBetter' },
        { key: 'p99_frame_time', sessionA: 10, sessionB: 12, delta: 2, percentageDelta: 20, direction: 'LowerIsBetter' }
    ] }));

    await p.run("fetchComparison('a', 'b')");

    const cells = p.el('comparison-table-body').children.map(row => row.children.map(cell => cell.textContent));
    assert.deepEqual(cells[0], ['Average Fps', '100.00', '110.00', '+10.00', '+10.0%', p.t('comparison.better')]);
    assert.equal(cells[1][5], p.t('comparison.worse'));
});

test('a failed comparison shows the server message as text', async () => {
    const p = page();
    p.on('GET /api/v1/benchmarks/history/compare', reply(400, { message: '<script>x</script>' }));

    await p.run("fetchComparison('a', 'b')");

    assert.equal(p.el('comparison-table-body').textContent, '<script>x</script>');
});

test('a missing chart is reported as empty', async () => {
    const p = page();

    await p.run("fetchSessionChart('missing')");

    assert.equal(p.el('chart-point-count').textContent, p.t('result.noChartData'));
});
