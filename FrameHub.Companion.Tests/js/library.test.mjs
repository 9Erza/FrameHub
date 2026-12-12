import test from 'node:test';
import assert from 'node:assert/strict';
import { loadPage, reply, settle } from './harness.mjs';

const game = extra => ({ id: 'g1', displayName: '<i>Game</i>', source: 'Steam', type: 'Game', ...extra });

async function library(...items) {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/library', reply(200, items));
    await page.run('fetchLibraryItems()');
    return page;
}

const launchButton = page => page.el('library-list').find('btn-launch')[0];

test('names are rendered as text and only a launchable game can be launched', async () => {
    const page = await library(game(), game({ id: 'g2', isRunning: true }), game({ id: 'g3', isExecutableMissing: true }));

    assert.equal(page.el('library-list').find('library-card-title')[0].textContent, '<i>Game</i>');
    assert.deepEqual(page.el('library-list').find('btn-launch').map(button => button.disabled), [false, true, true]);
});

test('empty and forbidden libraries each show their own state', async () => {
    const page = await library();
    assert.equal(page.el('library-empty').classList.contains('hidden'), false);
    assert.equal(page.el('library-loading').classList.contains('hidden'), true);

    page.on('GET /api/v1/library', reply(403, null));
    await page.run('fetchLibraryItems()');
    assert.equal(page.el('library-error').textContent, page.t('launch.forbidden'));
});

test('a launch reports the server outcome and refreshes the list', async () => {
    const page = await library(game());
    page.on('POST /api/v1/library/g1/launch', reply(200, { success: true, errorCode: 'launched' }));

    await launchButton(page).fire('click');

    const feedback = page.el('library-list').find('launch-feedback')[0];
    assert.equal(feedback.textContent, page.t('launch.launched'));
    assert.equal(launchButton(page).disabled, false);
    await page.clock.advance(1500);
    assert.equal(page.sent('GET /api/v1/library').length, 2);
});

test('icons are fetched once and the oldest URL is revoked when the cache is full', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/library', reply(200, [game({ hasIcon: true })]));
    page.on('GET /api/v1/library/g1/icon', reply(200, {}));
    await page.run('fetchLibraryItems()');
    await settle();
    await page.run('fetchLibraryItems()');
    await settle();
    assert.equal(page.sent('GET /api/v1/library/g1/icon').length, 1);

    page.run('for (let i = 0; i < iconUrlCacheCapacity; i++) setIconUrlCache("other" + i, "blob:other" + i)');

    assert.equal(page.run('iconUrlCache.size'), 200);
    assert.equal(page.revokedUrls.length, 1);
});

test('two renders racing for one icon keep a single object URL', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/library/g1/icon', reply(200, {}));

    await page.run("Promise.all([1, 2].map(() => loadCardIcon('g1', document.createElement('div'))))");

    assert.equal(page.revokedUrls.length, 1);
    assert.equal(page.run('iconUrlCache.size'), 1);
});

test('background app names are rendered as text', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/background-apps', reply(200, [{ id: 'app', displayName: '<b>Chat</b>' }]));

    await page.run('fetchBackgroundApps()');

    assert.equal(page.el('background-apps-list').find('library-card-title')[0].textContent, '<b>Chat</b>');
});

test('a background app operation cannot be started twice', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/background-apps', reply(200, [{ id: 'app', displayName: 'Chat', isRunning: true, canStop: true }]));
    page.on('POST /api/v1/background-apps/app/stop', reply(200, { success: true, errorCode: 'stop_succeeded' }));
    await page.run('fetchBackgroundApps()');
    const button = page.el('background-apps-list').find('btn')[0];

    await button.fire('click');
    await button.fire('click');
    await page.clock.advance(500);

    assert.equal(page.sent('POST /api/v1/background-apps/app/stop').length, 1);
    assert.equal(page.sent('GET /api/v1/background-apps').length, 2);
});

test('a forbidden background app action restores its button', async () => {
    const page = loadPage({ credential: 'valid' });
    page.on('GET /api/v1/background-apps', reply(200, [{ id: 'app', displayName: 'Chat', canStart: true }]));
    page.on('POST /api/v1/background-apps/app/start', reply(403, null));
    await page.run('fetchBackgroundApps()');
    const list = page.el('background-apps-list');

    await list.find('btn')[0].fire('click');

    assert.equal(list.find('btn')[0].disabled, false);
    assert.equal(list.find('launch-feedback')[0].textContent, page.t('backgroundApps.permissionUnavailable'));
});
