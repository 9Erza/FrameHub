'use strict';

    let isLibraryFetching = false;
    let cachedLibraryItems = null;
    // Bounded blob-URL cache (audit 2026-11): entries are object URLs that pin
    // decoded image bytes until revoked. Cap at 200 with FIFO eviction so a
    // long-lived phone session cannot accumulate icon URLs without limit.
    const iconUrlCache = new Map();
    const iconUrlCacheCapacity = 200;

    function setIconUrlCache(itemId, value) {
        if (iconUrlCache.has(itemId)) iconUrlCache.delete(itemId);
        iconUrlCache.set(itemId, value);
        while (iconUrlCache.size > iconUrlCacheCapacity) {
            const oldest = iconUrlCache.keys().next();
            if (oldest.done) break;
            const evicted = iconUrlCache.get(oldest.value);
            iconUrlCache.delete(oldest.value);
            if (typeof evicted === 'string') URL.revokeObjectURL(evicted);
        }
    }

    function createElement(tag, className, text) {
        const element = document.createElement(tag);
        element.className = className;
        if (text !== undefined) element.textContent = text;
        return element;
    }

    function createButton(className, text) {
        const button = createElement('button', className, text);
        button.type = 'button';
        return button;
    }

    function showActionFeedback(element, message, isSuccess) {
        element.textContent = message;
        element.className = 'launch-feedback ' + (isSuccess ? 'success' : 'error');
    }

    async function fetchLibraryItems() {
        if (isLibraryFetching) return;
        isLibraryFetching = true;

        setHidden(elements.libraryLoading, false);
        setHidden(elements.libraryError, true);
        setHidden(elements.libraryEmpty, true);

        try {
            const resp = await fetch('/api/v1/library', { headers: getAuthHeaders() });
            if (rejectExpiredCredential(resp)) {
                showLibraryError(uiText('launch.unauthorized', 'Authentication required.'));
            } else if (resp.status === 403) {
                showLibraryError(uiText('launch.forbidden', 'Permission required.'));
            } else if (!resp.ok) {
                showLibraryError(uiText('library.loadFailed', 'Failed to load library items.'));
            } else {
                cachedLibraryItems = await resp.json();
                renderLibraryItems(cachedLibraryItems);
            }
        } catch (_) {
            showLibraryError(uiText('library.loadFailed', 'Failed to load library items.'));
        } finally {
            isLibraryFetching = false;
            setHidden(elements.libraryLoading, true);
        }
    }

    function showLibraryError(msg) {
        if (elements.libraryList) elements.libraryList.innerHTML = '';
        setText(elements.libraryError, msg);
        setHidden(elements.libraryError, false);
    }

    function renderLibraryItems(items) {
        if (!elements.libraryList) return;
        elements.libraryList.innerHTML = '';
        setHidden(elements.libraryError, true);

        const isEmpty = !Array.isArray(items) || items.length === 0;
        setHidden(elements.libraryEmpty, !isEmpty);
        if (isEmpty) return;

        items.forEach(function (item) {
            elements.libraryList.appendChild(libraryCard(item));
        });
    }

    function libraryCard(item) {
        const card = createElement('div', 'library-card' + (item.isRunning ? ' is-running' : ''));
        const feedback = createElement('div', 'launch-feedback hidden');
        const actions = createElement('div', 'library-card-actions');
        actions.appendChild(launchButton(item, card, feedback));

        card.appendChild(libraryCardHeader(item));
        card.appendChild(actions);
        card.appendChild(feedback);
        return card;
    }

    function libraryCardHeader(item) {
        const header = createElement('div', 'library-card-header');
        const iconWrap = createElement('div', 'library-card-icon-wrap');
        if (item.hasIcon) {
            loadCardIcon(item.id, iconWrap);
        } else {
            renderIconPlaceholder(iconWrap);
        }

        const info = createElement('div', 'library-card-info');
        info.appendChild(createElement('h3', 'library-card-title', item.displayName || 'Unknown'));
        info.appendChild(libraryBadges(item));

        header.appendChild(iconWrap);
        header.appendChild(info);
        return header;
    }

    function libraryBadges(item) {
        const badges = createElement('div', 'library-card-badges');
        const add = function (className, text) {
            badges.appendChild(createElement('span', 'badge ' + className, text));
        };

        if (item.source) add('badge-source', item.source);
        if (item.type) add('badge-type', item.type);
        if (item.isRunning) add('badge-running', uiText('library.running', 'Running'));
        else if (item.isExecutableMissing) add('badge-warning', uiText('library.missingBadge', 'Missing'));
        return badges;
    }

    function launchButton(item, card, feedback) {
        const label = item.isRunning ? uiText('library.running', 'Running') : uiText('library.launch', 'Launch');
        const button = createButton('btn btn-primary btn-launch', label);

        if (item.isRunning) {
            button.disabled = true;
        } else if (item.isExecutableMissing) {
            button.disabled = true;
            button.title = uiText('launch.executable_missing', 'Game executable was not found on desktop.');
        } else {
            button.addEventListener('click', function () {
                handleLaunchItem(item, card, button, feedback);
            });
        }
        return button;
    }

    async function fetchIconUrl(itemId) {
        try {
            const resp = await fetch('/api/v1/library/' + encodeURIComponent(itemId) + '/icon', {
                headers: getAuthHeaders()
            });
            return resp.ok ? URL.createObjectURL(await resp.blob()) : null;
        } catch (_) {
            return null;
        }
    }

    async function loadCardIcon(itemId, wrapEl) {
        if (!iconUrlCache.has(itemId)) {
            const fetched = await fetchIconUrl(itemId);
            // A concurrent render may have cached this icon meanwhile: keep that URL only.
            if (!iconUrlCache.has(itemId)) setIconUrlCache(itemId, fetched);
            else if (fetched) URL.revokeObjectURL(fetched);
        }

        const url = iconUrlCache.get(itemId);
        if (!url) {
            renderIconPlaceholder(wrapEl);
            return;
        }
        const img = createElement('img', 'library-card-icon');
        img.alt = '';
        img.src = url;
        wrapEl.appendChild(img);
    }

    function renderIconPlaceholder(wrapEl) {
        wrapEl.appendChild(createElement('div', 'library-card-icon-placeholder', '🎮'));
    }

    async function handleLaunchItem(item, cardEl, btnLaunch, feedbackEl) {
        if (!item || !item.id) return;
        btnLaunch.disabled = true;
        const origText = btnLaunch.textContent;
        btnLaunch.textContent = uiText('library.launching', 'Launching...');
        feedbackEl.className = 'launch-feedback hidden';
        feedbackEl.textContent = '';

        try {
            const resp = await fetch('/api/v1/library/' + encodeURIComponent(item.id) + '/launch', {
                method: 'POST',
                headers: getAuthHeaders()
            });
            const outcome = commandOutcome(resp, await readJsonOrNull(resp), 'launched', 'launch_failed');
            showActionFeedback(feedbackEl, uiText('launch.' + outcome.code, outcome.code), outcome.success);

            if (outcome.success) {
                // Refresh library list shortly to update running state
                setTimeout(fetchLibraryItems, 1500);
            }
        } catch (_) {
            showActionFeedback(feedbackEl, uiText('launch.launch_failed', 'Launch failed.'), false);
        } finally {
            btnLaunch.disabled = false;
            btnLaunch.textContent = origText;
        }
    }

    // Trusted Background App Control (M10.1)
    let backgroundAppsFetchPromise = null;
    const backgroundAppOperations = new Set();

    function fetchBackgroundApps() {
        if (backgroundAppsFetchPromise) return backgroundAppsFetchPromise;
        backgroundAppsFetchPromise = fetchBackgroundAppsCore();
        return backgroundAppsFetchPromise;
    }

    async function fetchBackgroundAppsCore() {
        setHidden(elements.backgroundAppsLoading, false);
        setHidden(elements.backgroundAppsError, true);
        setHidden(elements.backgroundAppsEmpty, true);

        try {
            const resp = await fetch('/api/v1/background-apps', { headers: getAuthHeaders() });
            if (rejectExpiredCredential(resp)) {
                showBackgroundAppsError(uiText('backgroundApps.unauthorized', 'Authentication required.'));
            } else if (resp.status === 403) {
                showBackgroundAppsError(uiText('backgroundApps.permissionUnavailable', 'Background app permission is unavailable.'));
            } else if (!resp.ok) {
                showBackgroundAppsError(uiText('backgroundApps.loadFailed', 'Failed to load background apps.'));
            } else {
                renderBackgroundApps(await resp.json());
            }
        } catch (_) {
            showBackgroundAppsError(uiText('backgroundApps.loadFailed', 'Failed to load background apps.'));
        } finally {
            backgroundAppsFetchPromise = null;
            setHidden(elements.backgroundAppsLoading, true);
        }
    }

    function showBackgroundAppsError(message) {
        setText(elements.backgroundAppsList, '');
        setText(elements.backgroundAppsError, message);
        setHidden(elements.backgroundAppsError, false);
    }

    function renderBackgroundApps(items) {
        if (!elements.backgroundAppsList) return;
        elements.backgroundAppsList.textContent = '';
        setHidden(elements.backgroundAppsError, true);

        const isEmpty = !Array.isArray(items) || items.length === 0;
        setHidden(elements.backgroundAppsEmpty, !isEmpty);
        if (isEmpty) return;

        items.forEach(function (item) {
            elements.backgroundAppsList.appendChild(backgroundAppCard(item));
        });
    }

    function backgroundAppCard(item) {
        const card = createElement('div', 'library-card background-app-card' + (item.isRunning ? ' is-running' : ''));
        const info = createElement('div', 'library-card-info');
        info.appendChild(createElement('h3', 'library-card-title', item.displayName || ''));
        info.appendChild(createElement('span', 'badge ' + (item.isRunning ? 'badge-running' : 'badge-secondary'),
            item.isRunning ? uiText('backgroundApps.running', 'Running') : uiText('backgroundApps.stopped', 'Stopped')));

        const feedback = createElement('div', 'launch-feedback hidden');
        const actions = createElement('div', 'library-card-actions');
        actions.appendChild(backgroundAppButton(item, feedback));

        card.appendChild(info);
        card.appendChild(actions);
        card.appendChild(feedback);
        return card;
    }

    function backgroundAppButton(item, feedback) {
        const action = item.isRunning ? 'stop' : 'start';
        const button = createButton(item.isRunning ? 'btn btn-secondary' : 'btn btn-primary',
            uiText('backgroundApps.' + action, item.isRunning ? 'Stop' : 'Start'));
        button.disabled = item.isRunning ? !item.canStop : !item.canStart;
        button.addEventListener('click', function () {
            controlBackgroundApp(item, action, button, feedback);
        });
        return button;
    }

    async function controlBackgroundApp(item, action, button, feedback) {
        if (!item || !item.id || backgroundAppOperations.has(item.id)) return;
        backgroundAppOperations.add(item.id);
        button.disabled = true;
        const originalText = button.textContent;
        button.textContent = uiText('backgroundApps.busy', 'Busy...');
        feedback.textContent = '';
        feedback.className = 'launch-feedback hidden';
        let succeeded = false;

        try {
            succeeded = await sendBackgroundAppCommand(item.id, action, feedback);
            if (succeeded) {
                // Give the process time to appear or exit before re-reading the list.
                await new Promise(function (resolve) {
                    setTimeout(resolve, action === 'start' ? 1500 : 500);
                });
                await fetchBackgroundApps();
            }
        } catch (_) {
            showActionFeedback(feedback, uiText('backgroundApps.operationFailed', 'Operation failed.'), false);
        } finally {
            backgroundAppOperations.delete(item.id);
            if (!succeeded) {
                button.disabled = false;
                button.textContent = originalText;
            }
        }
    }

    /** True when the server carried the command out; the outcome is shown either way. */
    async function sendBackgroundAppCommand(itemId, action, feedback) {
        const resp = await fetch('/api/v1/background-apps/' + encodeURIComponent(itemId) + '/' + action, {
            method: 'POST',
            headers: getAuthHeaders()
        });
        if (rejectExpiredCredential(resp)) {
            showActionFeedback(feedback, uiText('backgroundApps.unauthorized', 'Authentication required.'), false);
            return false;
        }
        if (resp.status === 403) {
            showActionFeedback(feedback, uiText('backgroundApps.permissionUnavailable', 'Background app permission is unavailable.'), false);
            return false;
        }

        const codes = action === 'start' ? ['started', 'launch_failed'] : ['stop_succeeded', 'stop_failed'];
        const outcome = commandOutcome(resp, await readJsonOrNull(resp), ...codes);
        showActionFeedback(feedback, uiText('backgroundApps.' + outcome.code, outcome.code), outcome.success);
        return outcome.success;
    }
