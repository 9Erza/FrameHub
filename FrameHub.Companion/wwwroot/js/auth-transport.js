'use strict';

    const STORAGE_KEY = 'companion_credential';

    function getStoredCredential() {
        try {
            const persistent = localStorage.getItem(STORAGE_KEY);
            if (persistent) return persistent;

            // Backward compatibility: one-time in-browser migration from legacy sessionStorage
            const legacy = sessionStorage.getItem(STORAGE_KEY);
            if (legacy) {
                localStorage.setItem(STORAGE_KEY, legacy);
                try { sessionStorage.removeItem(STORAGE_KEY); } catch (_) { }
                return legacy;
            }
        } catch (_) {
            // Strict privacy or sandboxed fallback
            try { return sessionStorage.getItem(STORAGE_KEY); } catch (_) { }
        }
        return null;
    }

    function setStoredCredential(credential) {
        if (!credential) {
            clearStoredCredential();
            return;
        }
        try {
            localStorage.setItem(STORAGE_KEY, credential);
        } catch (_) { }
        try {
            sessionStorage.removeItem(STORAGE_KEY);
        } catch (_) { }
    }

    function clearStoredCredential() {
        try { localStorage.removeItem(STORAGE_KEY); } catch (_) { }
        try { sessionStorage.removeItem(STORAGE_KEY); } catch (_) { }
    }

    function getAuthHeaders() {
        const headers = { 'Content-Type': 'application/json' };
        const credential = getStoredCredential();
        if (credential) {
            headers['Authorization'] = 'Bearer ' + credential;
        }
        return headers;
    }

    function uiText(key, fallback) {
        const i18n = window.FrameHubI18n;
        return i18n ? i18n.t(key, fallback) : (fallback || key);
    }

    function isEnglishUi() {
        const i18n = window.FrameHubI18n;
        return !i18n || i18n.getCurrentLanguage() === 'en';
    }

    function setHidden(element, hidden) {
        if (element) element.classList.toggle('hidden', Boolean(hidden));
    }

    function setText(element, text) {
        if (element) element.textContent = text;
    }

    /** True when the server no longer accepts the stored credential; the UI returns to pairing. */
    function rejectExpiredCredential(resp) {
        if (resp.status !== 401) return false;
        clearStoredCredential();
        updateAuthUi(false, 'Pairing Required');
        return true;
    }

    async function readJsonOrNull(resp) {
        try {
            return await resp.json();
        } catch (_) {
            return null;
        }
    }

    /** The server's verdict on a command, falling back to the HTTP status. */
    function commandOutcome(resp, data, doneCode, failedCode) {
        const code = data && data.errorCode ? data.errorCode : (resp.ok ? doneCode : failedCode);
        const success = data && typeof data.success === 'boolean' ? data.success : resp.ok;
        return { code: code, success: success };
    }

    // Helper: Safe Error Message
    function getFriendlyErrorMessage(err, defaultMsg) {
        if (err && err.message) {
            return err.message;
        }
        return defaultMsg;
    }

    function showGlobalError(msg) {
        if (!msg) {
            elements.globalError.classList.add('hidden');
            return;
        }
        elements.globalError.textContent = msg;
        elements.globalError.classList.remove('hidden');
    }

    function hideGlobalError() {
        elements.globalError.classList.add('hidden');
    }

    // URL Fragment Parser (#v=1&t=...)
    function checkUrlPairingToken() {
        const hash = window.location.hash;
        if (hash) {
            const match = hash.match(/[#&]t=([^&]+)/);
            if (match && match[1]) {
                elements.pairingToken.value = decodeURIComponent(match[1]);
                if (window.history && typeof window.history.replaceState === 'function') {
                    const cleanUrl = window.location.pathname + window.location.search;
                    window.history.replaceState(null, '', cleanUrl);
                }
            }
        }
    }

    // Auth & Connection UI Update
    function updateAuthUi(isPaired, statusMsg) {
        renderAuthBadge(isPaired, statusMsg);

        const authStateChanged = lastAuthUiPaired !== isPaired;
        lastAuthUiPaired = isPaired;

        if (authStateChanged && !isPaired) {
            teardownTelemetryConnection(true);
        }

        setHidden(elements.pairingSection, isPaired);
        setHidden(elements.appNav, !isPaired);
        setHidden(document.getElementById('side-nav'), !isPaired);

        if (!isPaired) {
            [elements.homeView, elements.libraryView, elements.benchmarksView, elements.settingsView]
                .forEach(function (view) { setHidden(view, true); });
        } else if (authStateChanged) {
            switchTab(activeTab);
        }
    }

    function renderAuthBadge(isPaired, statusMsg) {
        const dot = elements.authBadge.querySelector('.status-dot');
        dot.className = 'status-dot ' + (isPaired ? 'connected' : 'disconnected');

        const text = authStatusText(isPaired, statusMsg);
        elements.authText.textContent = text;
        elements.authBadge.title = text;
    }

    function authStatusText(isPaired, statusMsg) {
        const i18n = window.FrameHubI18n;
        if (!i18n) return statusMsg;
        if (isPaired) return i18n.t('auth.connected');
        return i18n.t(statusMsg === 'Pairing Required' ? 'auth.required' : 'auth.disconnected');
    }

    // Single post-auth language sync with Desktop
    async function syncDesktopLanguageOnce() {
        if (desktopLanguageSynced) return;
        desktopLanguageSynced = true;

        try {
            const resp = await fetch('/api/v1/status', { headers: getAuthHeaders() });
            if (!resp.ok) return;

            const statusData = await resp.json();
            if (!statusData) return;
            showAppVersion(statusData.appVersion);
            adoptDesktopLanguage(statusData.desktopLanguage);
        } catch (_) { }
    }

    function showAppVersion(version) {
        if (!version) return;
        document.querySelectorAll('[data-app-version]').forEach(function (el) {
            el.textContent = version;
        });
    }

    function hasChosenLanguage() {
        try {
            return !!localStorage.getItem('companion_language');
        } catch (_) {
            return false;
        }
    }

    /** Follows the Desktop language unless one was chosen on this device. */
    function adoptDesktopLanguage(language) {
        if (!language || !window.FrameHubI18n || hasChosenLanguage()) return;

        window.FrameHubI18n.setLanguage(language, false);
        if (elements.languageSelect) {
            elements.languageSelect.value = window.FrameHubI18n.getCurrentLanguage();
        }
        // The language arrived after first render: re-render dynamic regions so no
        // stale-locale strings (e.g. history empty-state) survive the switch.
        try {
            switchTab(activeTab);
            fetchStatus();
            fetchHistory();
        } catch (_) { }
    }

    async function handlePairingSubmit(e) {
        e.preventDefault();
        const token = elements.pairingToken.value.trim();
        const name = elements.displayName.value.trim() || 'Companion Client';

        if (!token) return;

        setPairingBusy(true);
        elements.pairingError.classList.add('hidden');

        try {
            const response = await fetch('/api/v1/pairing/request', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ pairingToken: token, displayName: name })
            });

            if (response.ok) {
                completePairing(await response.json());
            } else {
                showPairingError(await rejectedPairingMessage(response));
            }
        } catch (err) {
            showPairingError(failedPairingMessage(err));
        } finally {
            setPairingBusy(false);
        }
    }

    function setPairingBusy(busy) {
        elements.btnPair.disabled = busy;
        setHidden(elements.pairingPending, !busy);
    }

    function showPairingError(message) {
        elements.pairingError.textContent = message;
        elements.pairingError.classList.remove('hidden');
    }

    function missingCredentialText() {
        return uiText('pairing.missingCredential', 'The server did not return a pairing credential.');
    }

    function completePairing(data) {
        if (!data.credential) throw new Error(missingCredentialText());

        setStoredCredential(data.credential);
        updateAuthUi(true, 'Paired Device');
        syncDesktopLanguageOnce();
        loadTargets();
        fetchHistory();
        fetchStatus();
        resetTelemetryTransportForNewCredential();
        initTelemetryConnection();
    }

    async function rejectedPairingMessage(response) {
        const errorData = await readJsonOrNull(response);
        // Backend descriptions are not guaranteed to be localized. Preserve
        // their detail in English, but never leak English-only text into PL.
        const serverMessage = errorData && typeof errorData.message === 'string'
            ? errorData.message.trim() : '';
        if (serverMessage && isEnglishUi()) return serverMessage;
        return uiText('pairing.failedStatus', 'Pairing failed (HTTP {status}).')
            .replace('{status}', String(response.status));
    }

    function failedPairingMessage(err) {
        const fallback = uiText('pairing.networkError', 'Network error during pairing request.');
        if (isEnglishUi()) return getFriendlyErrorMessage(err, fallback);
        return err && err.message === missingCredentialText() ? err.message : fallback;
    }

    let wsInstance = null;
    let telemetryPollInterval = null;
    let telemetryStaleTimeout = null;
    let telemetryReconnectTimeout = null;
    let telemetryConnectingGeneration = null;
    let telemetryConnectionGeneration = 0;
    let telemetryHttpRequestId = 0;
    let isUnloading = false;
    let telemetryTicketRetryAfter = 0;

    function isTelemetryBlocked() {
        return isUnloading || lastAuthUiPaired === false;
    }

    /** True once the transport that started an operation has been replaced or shut down. */
    function isStaleTelemetry(generation) {
        return generation !== telemetryConnectionGeneration || isTelemetryBlocked();
    }

    function isSocketOpen() {
        return Boolean(wsInstance) && wsInstance.readyState === WebSocket.OPEN;
    }

    function isSocketLive() {
        return isSocketOpen() || (Boolean(wsInstance) && wsInstance.readyState === WebSocket.CONNECTING);
    }

    async function initTelemetryConnection() {
        const generation = telemetryConnectionGeneration;
        if (!canRequestTicket(generation)) return;
        telemetryConnectingGeneration = generation;
        try {
            if (await requestTicketAndConnect(generation)) return;
        } catch (_) {
            telemetryTicketRetryAfter = Date.now() + 3000;
            scheduleTelemetryReconnect(3000, generation);
        }
        finally {
            if (telemetryConnectingGeneration === generation) telemetryConnectingGeneration = null;
        }

        if (!isStaleTelemetry(generation)) startTelemetryPolling();
    }

    function canRequestTicket(generation) {
        if (isTelemetryBlocked() || telemetryConnectingGeneration === generation) return false;
        if (telemetryReconnectTimeout) return false;
        if (Date.now() < telemetryTicketRetryAfter) {
            scheduleTelemetryReconnect(Math.max(1, telemetryTicketRetryAfter - Date.now()), generation);
            return false;
        }
        return !isSocketLive();
    }

    /** True when polling is not needed: a socket is connecting, or this transport is over. */
    async function requestTicketAndConnect(generation) {
        const ticketResp = await fetch('/api/v1/telemetry/ws-ticket', {
            method: 'POST',
            headers: getAuthHeaders()
        });

        if (isStaleTelemetry(generation) || rejectExpiredCredential(ticketResp)) return true;

        if (ticketResp.ok) {
            const ticketData = await ticketResp.json();
            if (ticketData && ticketData.ticket) {
                telemetryTicketRetryAfter = 0;
                connectWebSocket(ticketData.ticket, generation);
                return true;
            }
        } else if (ticketResp.status === 403) {
            telemetryTicketRetryAfter = Date.now() + 30000;
            scheduleTelemetryReconnect(30000, generation);
        } else {
            telemetryTicketRetryAfter = Date.now() + 3000;
            scheduleTelemetryReconnect(3000, generation);
        }
        return false;
    }

    function connectWebSocket(ticket, generation) {
        if (isStaleTelemetry(generation)) return;
        closeSocket(wsInstance);

        const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:';
        const wsUrl = protocol + '//' + window.location.host + '/api/v1/telemetry/ws';

        try {
            const socket = new WebSocket(wsUrl, ['framehub.v1', 'ticket.' + ticket]);
            wsInstance = socket;
            bindSocket(socket, generation);
        } catch (_) {
            startTelemetryPolling();
            scheduleTelemetryReconnect(3000, generation);
        }
    }

    function bindSocket(socket, generation) {
        const isCurrent = function () {
            return wsInstance === socket && generation === telemetryConnectionGeneration;
        };
        const accepts = function () {
            return isCurrent() && lastAuthUiPaired !== false;
        };

        socket.onopen = function () {
            if (!accepts()) return;
            telemetryTicketRetryAfter = 0;
            cancelTelemetryReconnect();
            stopTelemetryPolling();
        };

        socket.onmessage = function (evt) {
            if (!accepts()) return;
            try {
                renderTelemetry(JSON.parse(evt.data));
            } catch (_) { }
        };

        socket.onclose = function () {
            if (!isCurrent()) return;
            wsInstance = null;
            if (isTelemetryBlocked()) return;
            startTelemetryPolling();
            scheduleTelemetryReconnect(3000, generation);
        };

        socket.onerror = function () {
            try { socket.close(); } catch (_) { }
        };
    }

    function closeSocket(socket) {
        if (!socket) return;
        socket.onopen = null;
        socket.onmessage = null;
        socket.onerror = null;
        socket.onclose = null;
        try { socket.close(); } catch (_) { }
    }

    function scheduleTelemetryReconnect(delayMs, generation) {
        if (isStaleTelemetry(generation) || telemetryReconnectTimeout) return;
        telemetryReconnectTimeout = setTimeout(function () {
            telemetryReconnectTimeout = null;
            if (!isStaleTelemetry(generation)) {
                initTelemetryConnection();
            }
        }, delayMs);
    }

    function cancelTelemetryReconnect() {
        if (!telemetryReconnectTimeout) return;
        clearTimeout(telemetryReconnectTimeout);
        telemetryReconnectTimeout = null;
    }

    function resetTelemetryTransportForNewCredential() {
        telemetryConnectionGeneration++;
        telemetryConnectingGeneration = null;
        telemetryTicketRetryAfter = 0;
        cancelTelemetryReconnect();
    }

    function teardownTelemetryConnection(resetPresentation) {
        resetTelemetryTransportForNewCredential();

        const socket = wsInstance;
        wsInstance = null;
        closeSocket(socket);

        stopTelemetryPolling();
        if (telemetryStaleTimeout) {
            clearTimeout(telemetryStaleTimeout);
            telemetryStaleTimeout = null;
        }
        if (resetPresentation) resetTelemetryPresentation();
    }

    function startTelemetryPolling() {
        if (telemetryPollInterval || isTelemetryBlocked()) return;
        fetchTelemetryOnce();
        telemetryPollInterval = setInterval(fetchTelemetryOnce, 1000);
    }

    function stopTelemetryPolling() {
        if (!telemetryPollInterval) return;
        clearInterval(telemetryPollInterval);
        telemetryPollInterval = null;
    }

    /** Claims the next HTTP poll; the result is used only while the claim still holds. */
    function claimTelemetryRequest() {
        const generation = telemetryConnectionGeneration;
        const expectedPairedState = lastAuthUiPaired;
        const expectedCredential = getStoredCredential();
        const requestId = ++telemetryHttpRequestId;

        return function () {
            return requestId === telemetryHttpRequestId
                && !isStaleTelemetry(generation)
                && lastAuthUiPaired === expectedPairedState
                && getStoredCredential() === expectedCredential
                && !isSocketOpen();
        };
    }

    async function fetchTelemetryOnce() {
        if (isSocketOpen() || isTelemetryBlocked()) return;
        const ownsRequest = claimTelemetryRequest();

        try {
            const resp = await fetch('/api/v1/telemetry', { headers: getAuthHeaders() });
            if (!ownsRequest()) return;
            if (rejectExpiredCredential(resp) || !resp.ok) return;

            const data = await resp.json();
            if (!ownsRequest()) return;
            renderTelemetry(data);
            if (getStoredCredential() && !wsInstance) {
                initTelemetryConnection();
            }
        } catch (_) { }
    }
    // Start Benchmark
