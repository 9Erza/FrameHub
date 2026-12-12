import test from 'node:test';
import assert from 'node:assert/strict';
import { loadPage, reply } from './harness.mjs';

const processors = [{ index: 0, coreIndex: 0 }, { index: 1, coreIndex: 0, isThread: true }, { index: 2, coreIndex: 1 }];
const cpu = extra => ({
    available: true,
    sessionToken: 'token-1',
    gameDisplayName: 'Game',
    source: 'system',
    topology: { processors },
    currentSelection: { mode: 'affinity', indices: [0, 1, 2] },
    ...extra
});

async function cpuPage(state) {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/session-optimization/cpu', reply(200, state));
    await page.run('fetchSessionCpuState()');
    return page;
}

const text = (page, id) => page.el(id).textContent;
const hidden = (page, id) => page.el(id).classList.contains('hidden');

for (const active of [true, false]) {
    test(`an ${active ? 'active' : 'inactive'} session offers ${active ? 'restore' : 'apply'} only`, async () => {
        const page = loadPage({ credential: 'valid' });
        page.on('GET /api/v1/session-optimization', reply(200, { isSessionActive: active, suspendedProcessCount: 3, taskbarHidden: active }));

        await page.run('fetchOptimizationState()');

        assert.equal(hidden(page, 'btn-apply-optimization'), active);
        assert.equal(hidden(page, 'btn-restore-optimization'), !active);
        assert.equal(hidden(page, 'opt-taskbar-badge'), !active);
        assert.equal(text(page, 'opt-suspended-count'), '3');
    });
}

test('apply reports the server error code and restores the button', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('POST /api/v1/session-optimization/apply', reply(409, { success: false, errorCode: 'benchmark_active' }));
    const label = text(page, 'btn-apply-optimization');

    await page.run('handleApplyOptimization()');

    assert.equal(text(page, 'opt-feedback'), page.t('optimization.benchmark_active'));
    assert.equal(page.el('opt-feedback').classList.contains('error'), true);
    assert.equal(page.el('btn-apply-optimization').disabled, false);
    assert.equal(text(page, 'btn-apply-optimization'), label);
});

const summaries = [
    ['the system default', {}, 'optimization.cpu.modeLabel', page => `${page.t('optimization.cpu.defaultSetting')} (3 / 3)`],
    ['explicit CPU Sets', { source: 'profile', currentSelection: { mode: 'cpu-sets', indices: [0, 2] } }, 'optimization.cpu.cpuSets', () => '0, 2'],
    ['explicit affinity', { temporaryOverrideActive: true }, 'optimization.cpu.affinity', () => '0, 1, 2'],
    ['a reduced external mask', { currentSelection: { mode: 'affinity', indices: [2] } }, 'optimization.cpu.systemSetting', () => '2']
];

for (const [name, extra, label, summary] of summaries) {
    test(`the CPU summary describes ${name}`, async () => {
        const page = await cpuPage(cpu(extra));

        assert.equal(text(page, 'opt-cpu-mode-label'), page.t(label));
        assert.equal(text(page, 'opt-cpu-summary'), summary(page));
        assert.equal(hidden(page, 'btn-edit-cpu'), false);
    });
}

for (const [reason, key] of [['no_game', 'noGame'], ['protected_game', 'protected'], ['other', 'unavailable']]) {
    test(`unavailable CPU control explains ${reason}`, async () => {
        const page = await cpuPage({ available: false, unavailableReason: reason });

        assert.equal(text(page, 'opt-cpu-unavailable'), page.t(`optimization.cpu.${key}`));
        assert.equal(hidden(page, 'btn-edit-cpu'), true);
    });
}

test('a missing CPU scope keeps the device paired and hides editing', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/session-optimization/cpu', reply(403, null));

    await page.run('fetchSessionCpuState()');

    assert.equal(page.storedCredential(), 'valid');
    assert.equal(text(page, 'opt-cpu-unavailable'), page.t('optimization.cpu.permission'));
});

test('presets select processors and an empty selection cannot be applied', async () => {
    const page = await cpuPage(cpu());
    page.run('handleEditCpu()');
    const chips = page.el('opt-cpu-chips');

    page.run('handlePresetPhysical()');
    assert.deepEqual(chips.find('active').map(chip => chip.textContent), ['0', '2']);

    page.run('handlePresetClear()');
    assert.equal(page.el('btn-apply-cpu').disabled, true);
});

test('apply sends the session token and selection, then closes the editor', async () => {
    const page = await cpuPage(cpu());
    page.on('POST /api/v1/session-optimization/cpu', reply(200, { success: true }));
    page.run('handleEditCpu()');
    await page.el('opt-cpu-chips').children[1].fire('click');

    await page.run('handleApplyCpuOverride()');

    assert.deepEqual(page.sent('POST /api/v1/session-optimization/cpu')[0].body,
        { sessionToken: 'token-1', mode: 'cpu-sets', indices: [0, 2] });
    assert.equal(text(page, 'opt-cpu-feedback'), page.t('optimization.cpu.applied'));
    assert.equal(hidden(page, 'opt-cpu-editor'), true);
});

for (const [route, action] of [['cpu', 'handleApplyCpuOverride'], ['cpu/reset', 'handleResetCpuOverride']]) {
    test(`${action} reports a stale session`, async () => {
        const page = await cpuPage(cpu({ temporaryOverrideActive: true }));
        page.on(`POST /api/v1/session-optimization/${route}`, reply(409, { success: false, errorCode: 'stale_session' }));
        page.run('handleEditCpu()');

        await page.run(`${action}()`);

        assert.equal(text(page, 'opt-cpu-feedback'), page.t('optimization.cpu.stale'));
        assert.equal(hidden(page, 'opt-cpu-editor'), false);
    });
}

test('the editor closes when the session changes underneath it', async () => {
    const page = await cpuPage(cpu());
    page.run('handleEditCpu()');
    page.on('GET /api/v1/session-optimization/cpu', reply(200, cpu({ sessionToken: 'token-2' })));

    await page.run('fetchSessionCpuState()');

    assert.equal(hidden(page, 'opt-cpu-editor'), true);
});
