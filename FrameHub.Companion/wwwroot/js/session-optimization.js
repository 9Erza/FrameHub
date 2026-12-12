'use strict';

    let isOptFetching = false;
    let cachedOptState = null;
    let optPollIntervalId = null;

    function sessionText(key, fallback) {
        const i18n = window.FrameHubI18n;
        return i18n ? i18n.t(key, fallback) : (fallback || key);
    }

    function setHidden(element, hidden) {
        if (element) element.classList.toggle('hidden', Boolean(hidden));
    }

    function setText(element, text) {
        if (element) element.textContent = text;
    }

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

    async function fetchOptimizationState() {
        if (isOptFetching) return;
        isOptFetching = true;

        try {
            const resp = await fetch('/api/v1/session-optimization', { headers: getAuthHeaders() });
            if (rejectExpiredCredential(resp) || !resp.ok) return;

            const state = await resp.json();
            cachedOptState = state;
            renderOptimizationState(state);
        } catch (_) {
        } finally {
            isOptFetching = false;
        }
    }

    function renderOptimizationState(state) {
        if (!state) return;
        renderSessionSummary(state);
        setHidden(elements.optTaskbarBadge, !state.taskbarHidden);
        setHidden(elements.optRecoveryBadge, !state.isRecoveryPending);

        if (elements.btnApplyOpt && elements.btnRestoreOpt) {
            setHidden(elements.btnApplyOpt, state.isSessionActive);
            setHidden(elements.btnRestoreOpt, !state.isSessionActive);
        }
    }

    function renderSessionSummary(state) {
        if (elements.optStateBadge) {
            elements.optStateBadge.textContent = state.isSessionActive
                ? sessionText('optimization.active', 'Active')
                : sessionText('optimization.inactive', 'Inactive');
            elements.optStateBadge.className = 'badge ' + (state.isSessionActive ? 'badge-success' : 'badge-secondary');
        }
        setText(elements.optGameName, state.gameDisplayName || '--');
        setText(elements.optSuspendedCount, typeof state.suspendedProcessCount === 'number' ? state.suspendedProcessCount : '0');
    }

    const applyAction = {
        url: '/api/v1/session-optimization/apply',
        busy: ['optimization.applying', 'Starting...'],
        failed: ['optimization.apply_failed', 'Failed to start optimization.'],
        codes: { done: 'applied', failed: 'apply_failed' }
    };

    const restoreAction = {
        url: '/api/v1/session-optimization/restore',
        busy: ['optimization.restoring', 'Restoring...'],
        failed: ['optimization.restore_failed', 'Failed to restore session.'],
        codes: { done: 'restored', failed: 'restore_failed' }
    };

    function handleApplyOptimization() {
        return runSessionAction(elements.btnApplyOpt, applyAction);
    }

    function handleRestoreOptimization() {
        return runSessionAction(elements.btnRestoreOpt, restoreAction);
    }

    async function runSessionAction(button, action) {
        if (!button) return;
        button.disabled = true;
        const origText = button.textContent;
        button.textContent = sessionText(...action.busy);
        showOptFeedback('', false);

        try {
            const resp = await fetch(action.url, { method: 'POST', headers: getAuthHeaders() });
            showSessionOutcome(resp, await readJsonOrNull(resp), action.codes);
            setTimeout(fetchOptimizationState, 1000);
        } catch (_) {
            showOptFeedback(sessionText(...action.failed), false);
        } finally {
            button.disabled = false;
            button.textContent = origText;
        }
    }

    function showSessionOutcome(resp, data, codes) {
        const code = data && data.errorCode ? data.errorCode : (!resp.ok ? codes.failed : codes.done);
        const isSuccess = data && typeof data.success === 'boolean' ? data.success : resp.ok;
        showOptFeedback(sessionText('optimization.' + code, code), isSuccess);
    }

    function showOptFeedback(msg, isSuccess) {
        showFeedback(elements.optFeedback, msg, isSuccess);
    }

    function showCpuFeedback(msg, isSuccess) {
        showFeedback(elements.optCpuFeedback || elements.optFeedback, msg, isSuccess);
    }

    function showFeedback(target, msg, isSuccess) {
        if (!target) return;
        if (!msg) {
            target.classList.add('hidden');
            target.textContent = '';
            return;
        }
        target.textContent = msg;
        target.className = 'optimization-feedback ' + (isSuccess ? 'success' : 'error');
        target.classList.remove('hidden');
    }

    // ------------------------------------------------------------------
    // Game CPU Control (temporary active-game override)
    // ------------------------------------------------------------------

    let cpuState = null;
    let cpuPermissionDenied = false;
    let cpuEditorOpen = false;
    let cpuEditMode = 'cpu-sets';
    let selectedCpuIndices = new Set();
    let cpuEditorSessionToken = null;

    async function fetchSessionCpuState() {
        try {
            const resp = await fetch('/api/v1/session-optimization/cpu', { headers: getAuthHeaders() });
            if (rejectExpiredCredential(resp)) return;
            if (resp.status === 403) {
                // Still paired, but this device lacks the Game CPU Control read scope.
                cpuPermissionDenied = true;
                renderCpuState(cpuState);
                return;
            }
            if (!resp.ok) return;

            cpuPermissionDenied = false;
            cpuState = await resp.json();
            renderCpuState(cpuState);
        } catch (_) {
        }
    }

    function cpuProcessors(state) {
        return (state && state.topology && state.topology.processors) || [];
    }

    function selectedIndicesOf(selection) {
        return (selection && selection.indices) || [];
    }

    function cpuSourceText(state) {
        if (!state) return '--';
        if (state.temporaryOverrideActive) return sessionText('optimization.cpu.sourceOverride', 'Temporary override');
        if (state.source !== 'profile') return sessionText('optimization.cpu.sourceSystem', 'System');
        const profile = sessionText('optimization.cpu.sourceProfile', 'Game profile');
        return state.profileName ? profile + ' · ' + state.profileName : profile;
    }

    function cpuSelectionSummary(selection, totalCount) {
        const indices = selectedIndicesOf(selection);
        if (indices.length === 0) return sessionText('optimization.cpu.none', 'None');
        if (indices.length <= 8) return indices.join(', ');
        return indices.length + ' / ' + (totalCount || '?');
    }

    function getPhysicalProcessorIndices(processors) {
        if (!processors || !processors.length) return [];
        const nonThreads = processors.filter(function (p) { return !p.isThread; });
        if (nonThreads.length > 0) {
            return nonThreads.map(function (p) { return p.index; });
        }
        // Fallback: one logical processor per unique coreIndex
        const seen = new Set();
        const result = [];
        processors.forEach(function (p) {
            if (!seen.has(p.coreIndex)) {
                seen.add(p.coreIndex);
                result.push(p.index);
            }
        });
        return result;
    }

    function cpuPermissionText() {
        return sessionText('optimization.cpu.permission', 'This device does not have permission for Game CPU Assignment.');
    }

    const cpuUnavailableReasons = {
        no_game: ['optimization.cpu.noGame', 'No active game. Launch a game from the library or manually to view and temporarily change its CPU settings.'],
        protected_game: ['optimization.cpu.protected', 'CPU control is unavailable for this game due to security policies.']
    };

    /** Empty when CPU control can be used. */
    function cpuUnavailableNote(state) {
        if (cpuPermissionDenied) return cpuPermissionText();
        if (state && state.available) return '';
        const reason = state ? state.unavailableReason : '';
        return sessionText(...(cpuUnavailableReasons[reason] || ['optimization.cpu.unavailable', 'CPU control unavailable.']));
    }

    function describeCpuMode(state) {
        const selection = state && state.currentSelection;
        if (!selection || !state.available) {
            return { label: sessionText('optimization.cpu.modeLabel', 'CPU mode'), summary: '--' };
        }

        const total = cpuProcessors(state).length;
        const isExplicit = Boolean(state.temporaryOverrideActive) || state.source === 'profile';
        const isFullSelection = total > 0 && selectedIndicesOf(selection).length >= total;
        if (!isExplicit && isFullSelection) {
            // Default system state: all processors, no FrameHub profile or temporary override.
            return {
                label: sessionText('optimization.cpu.modeLabel', 'CPU mode'),
                summary: sessionText('optimization.cpu.defaultSetting', 'Default system setting') + ' (' + total + ' / ' + total + ')'
            };
        }
        return { label: cpuModeName(selection, isExplicit), summary: cpuSelectionSummary(selection, total) };
    }

    function cpuModeName(selection, isExplicit) {
        if (selection.mode === 'cpu-sets') return sessionText('optimization.cpu.cpuSets', 'CPU Sets');
        if (isExplicit && selection.mode === 'affinity') return sessionText('optimization.cpu.affinity', 'Affinity');
        // External or system setting with a reduced processor mask.
        return sessionText('optimization.cpu.systemSetting', 'System setting');
    }

    function renderCpuState(state) {
        if (!elements.optCpuSource) return;

        const note = cpuUnavailableNote(state);
        const available = !note;
        setText(elements.optCpuUnavailable, note);
        setHidden(elements.optCpuUnavailable, available);
        setText(elements.optCpuGameName, (state && state.gameDisplayName) || '--');
        setText(elements.optCpuSource, cpuSourceText(state));

        renderCpuMode(state);
        setHidden(elements.optCpuOverrideBadge, !(state && state.temporaryOverrideActive));
        setHidden(elements.btnEditCpu, !available);

        closeStaleCpuEditor(state, available);
        renderCpuRestoreButton(state);
    }

    function renderCpuMode(state) {
        if (!elements.optCpuModeLabel || !elements.optCpuSummary) return;
        const mode = describeCpuMode(state);
        elements.optCpuModeLabel.textContent = mode.label;
        elements.optCpuSummary.textContent = mode.summary;
    }

    /** The editor belongs to one session: close it when that changes or control is lost. */
    function closeStaleCpuEditor(state, available) {
        if (!cpuEditorOpen) return;
        if (!available || state.sessionToken !== cpuEditorSessionToken) setCpuEditorOpen(false);
    }

    function renderCpuRestoreButton(state) {
        showCpuRestoreWhileOverriding(state);
        setText(elements.btnRestoreCpu, state && state.profileName
            ? sessionText('optimization.cpu.restore', 'Restore profile settings')
            : sessionText('optimization.cpu.restoreOriginal', 'Restore initial settings'));
    }

    function showCpuRestoreWhileOverriding(state) {
        setHidden(elements.btnRestoreCpu, !(cpuEditorOpen && state && state.temporaryOverrideActive));
    }

    function setCpuEditorOpen(open) {
        cpuEditorOpen = open;
        setHidden(elements.optCpuEditor, !open);
        cpuEditorSessionToken = null;
        if (open && cpuState) startCpuEditing(cpuState);
        showCpuRestoreWhileOverriding(cpuState);
    }

    function startCpuEditing(state) {
        cpuEditorSessionToken = state.sessionToken;
        // Default edit mode is CPU Sets (recommended)
        setCpuEditMode('cpu-sets');
        const current = selectedIndicesOf(state.currentSelection);
        populateCpuChips(current.length > 0 ? current : allProcessorIndices(state));
    }

    function allProcessorIndices(state) {
        return cpuProcessors(state).map(function (p) { return p.index; });
    }

    function setCpuEditMode(mode) {
        cpuEditMode = mode;
        if (elements.btnCpuModeAffinity) elements.btnCpuModeAffinity.classList.toggle('active', mode === 'affinity');
        if (elements.btnCpuModeCpusets) elements.btnCpuModeCpusets.classList.toggle('active', mode === 'cpu-sets');
    }

    function populateCpuChips(selectedIndices) {
        const chips = elements.optCpuChips;
        const processors = cpuProcessors(cpuState);
        if (!chips || processors.length === 0) return;
        selectedCpuIndices = new Set(selectedIndices);
        while (chips.firstChild) chips.removeChild(chips.firstChild);

        processors.forEach(function (processor) {
            chips.appendChild(createCpuChip(processor));
        });

        updateApplyButtonState();
    }

    function cpuChipKind(processor) {
        if (processor.isECore) return { className: ' cpu-chip-ecore', suffix: 'E', hint: ' (E-core)' };
        if (processor.isThread) return { className: ' cpu-chip-thread', suffix: 'T', hint: ' (thread)' };
        return { className: '', suffix: '', hint: '' };
    }

    function createCpuChip(processor) {
        const kind = cpuChipKind(processor);
        const chip = document.createElement('button');
        chip.type = 'button';
        chip.className = 'cpu-chip' + kind.className;
        chip.textContent = String(processor.index) + kind.suffix;
        chip.title = 'CPU ' + processor.index + kind.hint;
        chip.classList.toggle('active', selectedCpuIndices.has(processor.index));
        chip.addEventListener('click', function () {
            toggleProcessor(processor.index, chip);
        });
        return chip;
    }

    function toggleProcessor(index, chip) {
        if (!selectedCpuIndices.delete(index)) selectedCpuIndices.add(index);
        chip.classList.toggle('active', selectedCpuIndices.has(index));
        updateApplyButtonState();
    }

    function updateApplyButtonState() {
        if (elements.btnApplyCpu) {
            elements.btnApplyCpu.disabled = selectedCpuIndices.size === 0;
        }
    }

    function handlePresetAll() {
        populateCpuChips(allProcessorIndices(cpuState));
    }

    function handlePresetPhysical() {
        populateCpuChips(getPhysicalProcessorIndices(cpuProcessors(cpuState)));
    }

    function handlePresetClear() {
        populateCpuChips([]);
    }

    function handleEditCpu() {
        if (!cpuState || !cpuState.available) return;
        setCpuEditorOpen(true);
    }

    async function handleApplyCpuOverride() {
        const sessionToken = cpuState && cpuState.sessionToken;
        if (!sessionToken || !elements.btnApplyCpu) return;

        if (selectedCpuIndices.size === 0) {
            showCpuFeedback(sessionText('optimization.cpu.invalid', 'Select at least one processor.'), false);
            return;
        }

        await runCpuCommand(elements.btnApplyCpu, {
            url: '/api/v1/session-optimization/cpu',
            body: { sessionToken: sessionToken, mode: cpuEditMode, indices: Array.from(selectedCpuIndices) },
            done: ['applied', 'Temporary CPU configuration applied.'],
            rejected: 'Failed to apply CPU configuration.',
            failed: ['optimization.cpu.applyFailed', 'Failed to apply CPU configuration.'],
            onSuccess: function () { setCpuEditorOpen(false); },
            keepDisabled: function () { return selectedCpuIndices.size === 0; }
        });
    }

    async function handleResetCpuOverride() {
        const sessionToken = cpuState && cpuState.sessionToken;
        if (!sessionToken || !elements.btnRestoreCpu) return;

        await runCpuCommand(elements.btnRestoreCpu, {
            url: '/api/v1/session-optimization/cpu/reset',
            body: { sessionToken: sessionToken },
            done: ['restored', 'CPU configuration restored.'],
            rejected: 'Failed to restore CPU configuration.',
            failed: ['optimization.cpu.restoreFailed', 'Failed to restore CPU configuration.'],
            onSuccess: function () { },
            keepDisabled: function () { return false; }
        });
    }

    async function runCpuCommand(button, command) {
        button.disabled = true;
        showCpuFeedback('', false);
        try {
            const resp = await fetch(command.url, {
                method: 'POST',
                headers: getAuthHeaders(),
                body: JSON.stringify(command.body)
            });

            if (rejectExpiredCredential(resp)) return;
            if (resp.status === 403) {
                showCpuFeedback(cpuPermissionText(), false);
                return;
            }

            const data = await readJsonOrNull(resp);
            const succeeded = !!(data && data.success);
            showCpuOutcome(resp, data, command);
            if (succeeded) command.onSuccess();
            setTimeout(fetchSessionCpuState, 500);
        } catch (_) {
            showCpuFeedback(sessionText(...command.failed), false);
        } finally {
            button.disabled = command.keepDisabled();
        }
    }

    function cpuOutcomeCode(resp, data, doneCode) {
        if (data && data.errorCode) return data.errorCode;
        return resp.ok ? doneCode : 'apply_failed';
    }

    function showCpuOutcome(resp, data, command) {
        const [doneCode, doneText] = command.done;
        const code = cpuOutcomeCode(resp, data, doneCode);
        if (code === 'stale_session' || code === 'target_lost') {
            showCpuFeedback(sessionText('optimization.cpu.stale', 'Session changed; refresh and try again.'), false);
        } else if (data && data.success) {
            showCpuFeedback(sessionText('optimization.cpu.' + doneCode, doneText), true);
        } else {
            showCpuFeedback(sessionText('optimization.cpu.' + code, (data && data.message) || command.rejected), false);
        }
    }

    // Initialization
