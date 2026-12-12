'use strict';

    let lastTelemetrySnapshot = null;
    let currentHardwareMonitorState = null;
    let isTogglingHardwareMonitor = false;

    function formatPercent(val) {
        return Number.isFinite(val) ? Math.round(val) + '%' : '--';
    }

    function isPositive(val) {
        return Number.isFinite(val) && val > 0;
    }

    function formatTemp(val) {
        return isPositive(val) ? Math.round(val) + '°C' : '--';
    }

    function toGigabytes(bytes) {
        return (bytes / (1024 * 1024 * 1024)).toFixed(1);
    }

    function formatRam(usedBytes, totalBytes) {
        if (!isPositive(usedBytes)) return '--';
        const total = isPositive(totalBytes) ? ' / ' + toGigabytes(totalBytes) : '';
        return toGigabytes(usedBytes) + total + '\u00A0GB';
    }

    function setMetricsUnknown(metrics) {
        metrics.forEach(function (metric) { setText(metric, '--'); });
    }

    function resetLivePerformanceMetrics() {
        setMetricsUnknown([elements.liveFps, elements.liveFrametime, elements.liveOneLow, elements.livePointOneLow]);
    }

    function resetHardwareMetrics() {
        setMetricsUnknown([elements.hwCpuLoad, elements.hwCpuTemp, elements.hwGpuLoad, elements.hwGpuTemp,
            elements.hwRamUsage, elements.hwVramUsage]);
        setHidden(elements.hwCpuElevationHint, true);
    }

    function updateHardwareMonitorUi(enabled) {
        const isEnabled = Boolean(enabled);

        if (elements.hwToggleDot) {
            elements.hwToggleDot.className = 'status-dot ' + (isEnabled ? 'connected' : 'disconnected');
        }
        setText(elements.hwToggleText, isEnabled
            ? uiText('home.hwStatusOn', 'Enabled')
            : uiText('home.hwStatusOff', 'Disabled'));
        if (elements.hwMonitorToggleBtn) {
            elements.hwMonitorToggleBtn.title = isEnabled
                ? uiText('home.hwDisableBtn', 'Disable monitoring')
                : uiText('home.hwEnableBtn', 'Enable monitoring');
        }

        setHidden(elements.hwGridContainer, !isEnabled);
        setHidden(elements.hwDisabledNotice, isEnabled);
        if (!isEnabled) resetHardwareMetrics();
    }

    function showHardwarePermissionNotice() {
        setHidden(elements.hwPermissionNotice, false);
    }

    function hideHardwarePermissionNotice() {
        setHidden(elements.hwPermissionNotice, true);
    }

    function setHardwareToggleBusy(busy) {
        if (elements.hwMonitorToggleBtn) elements.hwMonitorToggleBtn.disabled = busy;
        if (elements.hwEnableBtn) elements.hwEnableBtn.disabled = busy;
    }

    async function handleToggleHardwareMonitor(targetEnabled) {
        if (isTogglingHardwareMonitor) return;
        isTogglingHardwareMonitor = true;
        setHardwareToggleBusy(true);
        hideHardwarePermissionNotice();

        try {
            const resp = await fetch('/api/v1/telemetry/hardware-monitor', {
                method: 'POST',
                headers: getAuthHeaders(),
                body: JSON.stringify({ enabled: targetEnabled })
            });

            if (rejectExpiredCredential(resp)) return;

            if (resp.status === 403) {
                showHardwarePermissionNotice();
                return;
            }

            if (resp.ok) {
                const status = await resp.json();
                currentHardwareMonitorState = status;
                updateHardwareMonitorUi(status.enabled);
            }
        } catch (_) {
        } finally {
            isTogglingHardwareMonitor = false;
            setHardwareToggleBusy(false);
        }
    }

    function resetTelemetryPresentation() {
        lastTelemetrySnapshot = null;
        resetLivePerformanceMetrics();
        resetHardwareMetrics();
        renderCurrentGame(null, false);
    }

    function renderTelemetry(telemetry) {
        if (!telemetry) return;
        lastTelemetrySnapshot = telemetry;
        resetStaleTimer();

        const isBenchmarkActive = isBenchmarkRunning(currentStatus);
        renderCurrentGame(telemetry.currentGame, isBenchmarkActive);
        renderLivePerformance(telemetry.livePerformance, isBenchmarkActive);

        if (telemetry.hardwareMonitor) {
            currentHardwareMonitorState = telemetry.hardwareMonitor;
            updateHardwareMonitorUi(telemetry.hardwareMonitor.enabled);
        }
        renderHardware(telemetry.hardware);
    }

    function renderCurrentGame(game, isBenchmarkActive) {
        const running = Boolean(game && game.isRunning);
        setText(elements.liveGameName, currentGameName(game, running));

        if (elements.liveGameBadge) {
            elements.liveGameBadge.textContent = running
                ? uiText('home.gameRunning', 'Running')
                : uiText('home.gameNotRunning', 'Not Running');
            elements.liveGameBadge.className = 'badge ' + (running ? 'badge-success' : 'badge-secondary');
        }
        if (elements.liveStatusDot) {
            const state = isBenchmarkActive ? ' benchmark-active' : ' active';
            elements.liveStatusDot.className = 'live-indicator-dot' + (running ? state : '');
        }
    }

    function currentGameName(game, running) {
        if (!running) return uiText('home.noGame', 'No Game Detected');
        return game.displayName || uiText('home.gameRunning', 'Running Game');
    }

    /** Live metrics pause while a benchmark owns the frame source. */
    function renderLivePerformance(live, isBenchmarkActive) {
        setHidden(elements.benchmarkActiveNotice, !isBenchmarkActive);

        if (isBenchmarkActive || !live || !Number.isFinite(live.currentFps)) {
            resetLivePerformanceMetrics();
            return;
        }
        setText(elements.liveFps, live.currentFps.toFixed(1));
        setText(elements.liveFrametime, formatNumber(live.currentFrametimeMs, 1, ' ms'));
        setText(elements.liveOneLow, formatNumber(live.onePercentLowFps, 1));
        setText(elements.livePointOneLow, formatNumber(live.pointOnePercentLowFps, 1));
    }

    function renderHardware(hw) {
        const enabled = currentHardwareMonitorState ? currentHardwareMonitorState.enabled : Boolean(hw);
        if (!enabled || !hw) {
            resetHardwareMetrics();
            // Without readings an enabled monitor suggests elevation; a disabled one says nothing.
            setHidden(elements.hwCpuElevationHint, !enabled);
            return;
        }

        setText(elements.hwCpuLoad, formatPercent(hw.cpuUtilizationPercent));
        setText(elements.hwCpuTemp, formatTemp(hw.cpuTemperatureCelsius));
        setText(elements.hwGpuLoad, formatPercent(hw.gpuUtilizationPercent));
        setText(elements.hwGpuTemp, formatTemp(hw.gpuTemperatureCelsius));
        setText(elements.hwRamUsage, formatRam(hw.ramUsedBytes, hw.ramTotalBytes));
        setText(elements.hwVramUsage, formatRam(hw.vramUsedBytes, hw.vramTotalBytes));
        setHidden(elements.hwCpuElevationHint, isPositive(hw.cpuTemperatureCelsius));
    }

    function resetStaleTimer() {
        if (telemetryStaleTimeout) clearTimeout(telemetryStaleTimeout);
        telemetryStaleTimeout = setTimeout(function () {
            resetTelemetryPresentation();
        }, 3500);
    }
