'use strict';

    // ------------------------------------------------------------------
    // Frametime chart
    // ------------------------------------------------------------------

    const chartPadding = { top: 20, right: 20, bottom: 30, left: 50 };

    function drawFrametimeChart(points) {
        const canvas = elements.frametimeCanvas;
        if (!canvas) return;
        const ctx = canvas.getContext('2d');
        ctx.clearRect(0, 0, canvas.width, canvas.height);

        if (!Array.isArray(points) || points.length === 0) {
            drawEmptyChart(ctx, canvas);
            return;
        }

        elements.chartPointCount.textContent = points.length + ' ' + uiText('result.chartPoints', 'points (Downsampled)');
        const scale = chartScale(points, canvas.width, canvas.height);
        drawChartGrid(ctx, scale);
        drawChartLine(ctx, scale, points);
    }

    function drawEmptyChart(ctx, canvas) {
        const text = uiText('result.noChartData', 'No frametime data available');
        elements.chartPointCount.textContent = text;
        ctx.fillStyle = '#64748b';
        ctx.font = '14px sans-serif';
        ctx.fillText(text, canvas.width / 2 - 80, canvas.height / 2);
    }

    /** Frame time range with a margin, so the line never touches the plot edges. */
    function frameTimeRange(points) {
        let min = Infinity;
        let max = -Infinity;
        points.forEach(p => {
            if (p.frameTimeMs < min) min = p.frameTimeMs;
            if (p.frameTimeMs > max) max = p.frameTimeMs;
        });
        if (!isFinite(min)) min = 0;
        if (!isFinite(max) || max <= min) max = min + 10;

        const margin = (max - min) * 0.1 || 2;
        return { min: Math.max(0, min - margin), max: max + margin };
    }

    function chartScale(points, width, height) {
        const plotW = width - chartPadding.left - chartPadding.right;
        const plotH = height - chartPadding.top - chartPadding.bottom;
        const minX = points[0].elapsedSeconds;
        const lastX = points[points.length - 1].elapsedSeconds;
        const maxX = lastX <= minX ? minX + 1 : lastX;
        const range = frameTimeRange(points);

        return {
            width, height, plotW, minX, maxX,
            minY: range.min,
            maxY: range.max,
            x: value => chartPadding.left + ((value - minX) / (maxX - minX)) * plotW,
            y: value => chartPadding.top + plotH - ((value - range.min) / (range.max - range.min)) * plotH
        };
    }

    function drawChartGrid(ctx, scale) {
        ctx.strokeStyle = '#334155';
        ctx.lineWidth = 1;
        ctx.fillStyle = '#94a3b8';
        ctx.font = '11px sans-serif';

        const yGridCount = 4;
        for (let i = 0; i <= yGridCount; i++) {
            const value = scale.minY + (scale.maxY - scale.minY) * (i / yGridCount);
            const yPos = scale.y(value);

            ctx.beginPath();
            ctx.moveTo(chartPadding.left, yPos);
            ctx.lineTo(scale.width - chartPadding.right, yPos);
            ctx.stroke();

            ctx.fillText(value.toFixed(1) + 'ms', 5, yPos + 4);
        }

        const xGridCount = 5;
        for (let i = 0; i <= xGridCount; i++) {
            const value = scale.minX + (scale.maxX - scale.minX) * (i / xGridCount);
            ctx.fillText(value.toFixed(1) + 's', scale.x(value) - 10, scale.height - 8);
        }
    }

    function drawChartLine(ctx, scale, points) {
        ctx.beginPath();
        ctx.strokeStyle = '#3b82f6';
        ctx.lineWidth = 2;

        points.forEach((p, index) => {
            const x = scale.x(p.elapsedSeconds);
            const y = scale.y(p.frameTimeMs);
            if (index === 0) {
                ctx.moveTo(x, y);
            } else {
                ctx.lineTo(x, y);
            }
        });
        ctx.stroke();
    }

    async function fetchSessionChart(sessionId) {
        try {
            const response = await fetch('/api/v1/benchmarks/history/' + sessionId + '/chart?buckets=200', {
                headers: getAuthHeaders()
            });
            const chartData = response.ok ? await response.json() : null;
            drawFrametimeChart(chartData && chartData.points);
        } catch (_) {
            drawFrametimeChart(null);
        }
    }

    // ------------------------------------------------------------------
    // Targets and capture status
    // ------------------------------------------------------------------

    async function loadTargets() {
        try {
            const response = await fetch('/api/v1/benchmarks/targets', {
                headers: getAuthHeaders()
            });

            if (rejectExpiredCredential(response)) return;
            if (response.status === 403) {
                // Authenticated but missing read:benchmarks. Never claim a server error or
                // "no games": clear stale options and present an explicit permission state.
                showTargetPlaceholder(
                    uiText('benchmark.targetsPermissionRequired', 'Benchmark target permission required'),
                    uiText('benchmark.permissionRequired', 'Permission required'));
                return;
            }

            if (!response.ok) throw new Error('Failed to load benchmark targets.');

            renderTargets(await response.json());
        } catch (_) {
            elements.targetCountBadge.textContent = uiText('benchmark.targetsUnavailable', 'Targets unavailable');
        }
    }

    function targetOption(value, text) {
        const option = document.createElement('option');
        option.value = value;
        option.textContent = text;
        return option;
    }

    function showTargetPlaceholder(optionText, badgeText) {
        elements.targetSelect.innerHTML = '';
        elements.targetSelect.appendChild(targetOption('', optionText));
        elements.targetSelect.disabled = true;
        elements.targetCountBadge.textContent = badgeText;
    }

    function renderTargets(targets) {
        const available = uiText('benchmark.targetsAvailable', 'available');
        if (!Array.isArray(targets) || targets.length === 0) {
            showTargetPlaceholder(uiText('benchmark.noTargets', 'No running games detected'), '0 ' + available);
            return;
        }

        elements.targetSelect.innerHTML = '';
        targets.forEach(t => {
            elements.targetSelect.appendChild(targetOption(t.targetId, t.displayName || t.targetId));
        });
        elements.targetSelect.disabled = false;
        elements.targetCountBadge.textContent = targets.length + ' ' + available;
    }

    function isBenchmarkRunning(status) {
        if (!status) return false;
        return Boolean(status.isActive) || ['Waiting', 'Capturing', 'Completing', 'Stopping'].includes(status.state);
    }

    async function fetchStatus() {
        if (isPollPending) return;
        isPollPending = true;

        try {
            const response = await fetch('/api/v1/benchmarks/status', {
                headers: getAuthHeaders()
            });

            if (rejectExpiredCredential(response)) return;
            if (response.status === 403) {
                if (getStoredCredential()) updateAuthUi(true, 'Paired Device');
                return;
            }

            if (response.ok) {
                showConnectedState();
                currentStatus = await response.json();
                renderStatus(currentStatus);
                hideGlobalError();
            } else if (response.status === 503) {
                showGlobalError(uiText('errors.serviceUnavailable', 'Benchmark provider service is unavailable.'));
            }
        } catch (_) {
            // Silently ignore minor intermittent polling network errors
        } finally {
            isPollPending = false;
        }
    }

    function showConnectedState() {
        if (getStoredCredential()) {
            updateAuthUi(true, 'Paired Device');
            syncDesktopLanguageOnce();
        } else {
            updateAuthUi(false, 'Localhost / Unpaired');
        }
    }

    function renderStatus(status) {
        const state = status.state || 'Idle';
        const isActive = !!status.isActive;

        if (state !== 'Completed') {
            hasFetchedResultForCurrentCompletedState = false;
        }

        renderStateBadge(state);
        renderCaptureProgress(status, state, isActive);

        // Buttons Enable/Disable logic derived strictly from backend status
        elements.btnStart.disabled = isActive || !elements.targetSelect.value;
        elements.btnStop.disabled = !(state === 'Waiting' || state === 'Capturing');

        if (state === 'Failed' && status.errorCode) {
            showGlobalError(uiText('errors.captureFailed', 'Benchmark capture failed: ') + status.errorCode);
        }

        if (state === 'Completed') loadCompletedResultOnce();

        renderLiveMode(status);
    }

    function renderStateBadge(state) {
        const i18n = window.FrameHubI18n;
        elements.stateText.textContent = i18n ? i18n.translateState(state) : state;
        elements.stateBadge.className = 'state-pill state-' + state.toLowerCase();
    }

    function renderCaptureProgress(status, state, isActive) {
        elements.statusTarget.textContent = status.targetDisplayName || uiText('benchmark.noneSelected', 'None selected');

        const countingDown = state === 'Waiting' && typeof status.remainingCountdownSeconds === 'number';
        elements.statusCountdown.textContent = countingDown ? status.remainingCountdownSeconds + 's' : '--';

        const hasElapsed = typeof status.elapsedSeconds === 'number';
        elements.statusElapsed.textContent = (hasElapsed ? status.elapsedSeconds.toFixed(1) : '0.0') + 's';

        elements.progressBar.style.width = captureProgress(status, state, isActive) + '%';
    }

    function captureProgress(status, state, isActive) {
        const duration = parseInt(elements.durationSelect.value, 10) || 60;
        if (isActive && typeof status.elapsedSeconds === 'number' && duration > 0) {
            return Math.min(100, Math.max(0, (status.elapsedSeconds / duration) * 100));
        }
        return state === 'Completed' ? 100 : 0;
    }

    function loadCompletedResultOnce() {
        if (!hasFetchedResultForCurrentCompletedState && !isFetchingCompletedResult) {
            fetchLatestResult();
        }
    }

    function renderLiveMode(status) {
        if (lastTelemetrySnapshot) {
            renderTelemetry(lastTelemetrySnapshot);
            return;
        }
        if (!elements.benchmarkActiveNotice) return;

        const running = isBenchmarkRunning(status);
        setHidden(elements.benchmarkActiveNotice, !running);
        if (running) resetLivePerformanceMetrics();
    }

    // ------------------------------------------------------------------
    // Capture commands and results
    // ------------------------------------------------------------------

    async function serverMessage(response, fallback) {
        const data = await readJsonOrNull(response);
        return data && data.message ? data.message : fallback;
    }

    async function handleStart() {
        const targetId = elements.targetSelect.value;
        if (!targetId) {
            showGlobalError('Please select a valid benchmark target.');
            return;
        }

        elements.btnStart.disabled = true;
        hideGlobalError();

        try {
            const response = await fetch('/api/v1/benchmarks/start', {
                method: 'POST',
                headers: getAuthHeaders(),
                body: JSON.stringify({
                    targetId: targetId,
                    durationSeconds: parseInt(elements.durationSelect.value, 10) || 60,
                    countdownSeconds: parseInt(elements.countdownSelect.value, 10) || 0
                })
            });

            if (response.status === 409) {
                showGlobalError('A benchmark capture is already in progress.');
            } else if (!response.ok) {
                showGlobalError(await serverMessage(response, 'Failed to start benchmark.'));
            } else {
                fetchStatus();
            }
        } catch (err) {
            showGlobalError(getFriendlyErrorMessage(err, 'Network error starting benchmark.'));
        }
    }

    async function handleStop() {
        elements.btnStop.disabled = true;
        hideGlobalError();

        try {
            const response = await fetch('/api/v1/benchmarks/stop', {
                method: 'POST',
                headers: getAuthHeaders()
            });

            if (!response.ok) {
                showGlobalError(await serverMessage(response, 'Failed to stop benchmark.'));
            } else {
                fetchStatus();
            }
        } catch (err) {
            showGlobalError(getFriendlyErrorMessage(err, 'Network error stopping benchmark.'));
        }
    }

    /** Parsed body of a history request, or null when the server did not answer with one. */
    async function fetchHistoryJson(path) {
        const response = await fetch('/api/v1/benchmarks/history' + path, {
            headers: getAuthHeaders()
        });
        return response.ok ? response.json() : null;
    }

    async function fetchLatestResult() {
        if (isFetchingCompletedResult) return;
        isFetchingCompletedResult = true;

        try {
            const list = await fetchHistoryJson('?limit=1');
            const latest = list && Array.isArray(list.sessions) ? list.sessions[0] : null;
            if (latest) await showLatestResult(latest.sessionId);
        } catch (_) {
        } finally {
            isFetchingCompletedResult = false;
        }
    }

    async function showLatestResult(sessionId) {
        if (sessionId !== lastCompletedSessionId) {
            const detail = await fetchHistoryJson('/' + sessionId);
            if (!detail) return;
            lastCompletedSessionId = sessionId;
            renderResultDetail(detail);
            fetchHistory();
        }
        hasFetchedResultForCurrentCompletedState = true;
    }

    function formatNumber(value, digits, suffix = '') {
        return typeof value === 'number' ? value.toFixed(digits) + suffix : '--';
    }

    function formatSigned(value, digits, suffix = '') {
        return (value > 0 ? '+' : '') + formatNumber(value, digits, suffix);
    }

    function renderResultDetail(detail) {
        elements.resGameName.textContent = detail.gameDisplayName || 'Benchmark Session';
        elements.resAvgFps.textContent = formatNumber(detail.averageFps, 1);
        elements.resOneLow.textContent = formatNumber(detail.onePercentLowFps, 1);
        elements.resPointOneLow.textContent = formatNumber(detail.pointOnePercentLowFps, 1);
        elements.resP99Frametime.textContent = formatNumber(detail.p99FrameTimeMs, 1, ' ms');
        elements.resDuration.textContent = formatNumber(detail.durationSeconds, 1, 's');
        elements.resQuality.textContent = detail.qualityLevel || 'Valid';

        elements.resultSection.classList.remove('hidden');

        if (detail.sessionId) {
            fetchSessionChart(detail.sessionId);
        }
    }

    // ------------------------------------------------------------------
    // Comparison
    // ------------------------------------------------------------------

    function textCell(text, className = '') {
        const cell = document.createElement('td');
        cell.className = className;
        cell.textContent = text;
        return cell;
    }

    function tableRow(cells) {
        const row = document.createElement('tr');
        cells.forEach(cell => row.appendChild(cell));
        return row;
    }

    function updateCompareButtonState() {
        const count = selectedSessionIds.size;
        elements.btnCompareSessions.textContent = uiText('history.compareBtn', 'Compare Selected') + ' (' + count + '/2)';
        elements.btnCompareSessions.disabled = count !== 2;
    }

    function handleCompareClick() {
        if (selectedSessionIds.size !== 2) return;
        const arr = Array.from(selectedSessionIds);
        fetchComparison(arr[0], arr[1]);
    }

    function handleCloseComparison() {
        elements.comparisonSection.classList.add('hidden');
    }

    async function fetchComparison(sessionAId, sessionBId) {
        elements.comparisonSection.classList.remove('hidden');
        showComparisonMessage(uiText('comparison.loading', 'Loading comparison...'));

        try {
            const response = await fetch('/api/v1/benchmarks/history/compare?sessionA=' + sessionAId + '&sessionB=' + sessionBId, {
                headers: getAuthHeaders()
            });

            if (response.ok) {
                renderComparison(await response.json());
            } else {
                showComparisonMessage(await serverMessage(response, 'Failed to compare sessions.'), 'var(--danger)');
            }
        } catch (_) {
            showComparisonMessage('Network error comparing sessions.', 'var(--danger)');
        }
    }

    function showComparisonMessage(message, color = '') {
        const cell = textCell(message, 'text-center text-muted');
        cell.colSpan = 6;
        cell.style.color = color;
        elements.comparisonTableBody.replaceChildren(tableRow([cell]));
    }

    function renderComparisonSide(nameElement, dateElement, session) {
        nameElement.textContent = session ? session.gameDisplayName : '--';
        dateElement.textContent = session ? new Date(session.capturedAtUtc).toLocaleString() : '--';
    }

    function renderComparison(data) {
        renderComparisonSide(elements.compAName, elements.compADate, data.sessionA);
        renderComparisonSide(elements.compBName, elements.compBDate, data.sessionB);

        elements.comparisonTableBody.innerHTML = '';
        if (Array.isArray(data.metrics)) {
            data.metrics.forEach(metric => elements.comparisonTableBody.appendChild(comparisonRow(metric)));
        }
    }

    /** Positive when session B improved, whichever way the metric is better. */
    function comparisonGain(metric) {
        if (metric.direction === 'HigherIsBetter') return metric.delta;
        return metric.direction === 'LowerIsBetter' ? -metric.delta : 0;
    }

    function directionCell(metric) {
        const gain = comparisonGain(metric);
        if (gain > 0) return textCell(uiText('comparison.better', '▲ Better'), 'dir-higher');
        if (gain < 0) return textCell(uiText('comparison.worse', '▼ Worse'), 'dir-lower');
        return textCell(uiText('comparison.neutral', 'Neutral'), 'dir-neutral');
    }

    function comparisonRow(metric) {
        return tableRow([
            textCell(formatMetricKey(metric.key)),
            textCell(formatNumber(metric.sessionA, 2)),
            textCell(formatNumber(metric.sessionB, 2)),
            textCell(formatSigned(metric.delta, 2)),
            textCell(formatSigned(metric.percentageDelta, 1, '%')),
            directionCell(metric)
        ]);
    }

    function formatMetricKey(key) {
        if (!key) return '--';
        return key.replace(/_/g, ' ').replace(/\b\w/g, l => l.toUpperCase());
    }

    // ------------------------------------------------------------------
    // History table
    // ------------------------------------------------------------------

    async function fetchHistory() {
        try {
            const data = await fetchHistoryJson('?limit=10');
            if (data) renderHistory(data.sessions);
        } catch (_) { }
    }

    function renderHistory(sessions) {
        elements.historyTableBody.innerHTML = '';

        if (!Array.isArray(sessions) || sessions.length === 0) {
            const message = uiText('history.noSessions', 'No benchmark sessions recorded yet.');
            elements.historyTableBody.innerHTML = '<tr><td colspan="7" class="text-center text-muted">' + message + '</td></tr>';
            return;
        }

        sessions.forEach(session => elements.historyTableBody.appendChild(historyRow(session)));
    }

    function historyRow(session) {
        return tableRow([
            selectionCell(session.sessionId),
            textCell(session.gameDisplayName || 'Unknown Game'),
            statusCell(session.status),
            textCell(formatNumber(session.durationSeconds, 1, 's')),
            textCell(formatNumber(session.averageFps, 1)),
            textCell(new Date(session.capturedAtUtc).toLocaleString()),
            viewCell(session.sessionId)
        ]);
    }

    function selectionCell(sessionId) {
        const cell = textCell('', 'text-center');
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.checked = selectedSessionIds.has(sessionId);
        checkbox.addEventListener('change', function () {
            toggleSessionSelection(sessionId, checkbox);
        });
        cell.appendChild(checkbox);
        return cell;
    }

    /** At most two sessions can be compared; a third selection is refused. */
    function toggleSessionSelection(sessionId, checkbox) {
        if (!checkbox.checked) {
            selectedSessionIds.delete(sessionId);
        } else if (selectedSessionIds.size >= 2) {
            checkbox.checked = false;
            return;
        } else {
            selectedSessionIds.add(sessionId);
        }
        updateCompareButtonState();
    }

    function statusCell(status) {
        const i18n = window.FrameHubI18n;
        const badge = document.createElement('span');
        badge.className = 'badge ' + (status === 'Completed' ? 'badge-success' : 'badge-secondary');
        badge.textContent = i18n ? i18n.translateState(status) : (status || 'Done');
        const cell = document.createElement('td');
        cell.appendChild(badge);
        return cell;
    }

    function viewCell(sessionId) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn btn-sm btn-secondary';
        button.textContent = uiText('history.loadBtn', 'View');
        button.addEventListener('click', async function () {
            try {
                const detail = await fetchHistoryJson('/' + sessionId);
                if (detail) renderResultDetail(detail);
            } catch (_) { }
        });
        const cell = document.createElement('td');
        cell.appendChild(button);
        return cell;
    }
