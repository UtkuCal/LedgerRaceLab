const MODE_NAMES = { 1: 'Unprotected', 2: 'FOR UPDATE', 3: 'Conditional UPDATE', 4: 'SERIALIZABLE + retry' };
const SCENARIO_COLORS = { hot: '#e5484d', cold: '#3e63dd' };
const number = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 });
const decimal = new Intl.NumberFormat('en-US', { maximumFractionDigits: 1 });
const $ = (id) => document.getElementById(id);

const charts = {};
let wasRunning = false;
let lastAccountsPoll = 0;

async function api(path, options) {
  const response = await fetch(path, options);
  const body = await response.json().catch(() => null);
  if (!response.ok) {
    throw new Error(body?.error ?? `HTTP ${response.status}`);
  }
  return body;
}

function postJson(path, data) {
  return api(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(data),
  });
}

function upsertChart(id, config) {
  if (charts[id]) {
    charts[id].data = config.data;
    charts[id].options = config.options;
    charts[id].update('none');
    return;
  }
  charts[id] = new Chart($(id), config);
}

function signed(value) {
  return (value > 0 ? '+' : '') + number.format(value);
}

async function loadHealth() {
  try {
    const health = await api('/api/health');
    $('healthDot').className = 'dot ok';
    $('healthText').textContent = 'Database connected';
    setRunning(health.running);
  } catch (error) {
    $('healthDot').className = 'dot bad';
    $('healthText').textContent = `Database error: ${error.message}`;
  }
}

async function loadAccounts() {
  const snapshot = await api('/api/accounts?limit=20');
  const drift = snapshot.moneyDrift;

  $('moneyTotal').textContent = number.format(snapshot.totalBalance);
  $('moneyTotal').classList.toggle('bad', drift !== 0);
  $('moneyExpected').textContent = number.format(snapshot.expectedTotal);
  $('moneyDrift').textContent = drift === 0 ? 'No drift' : `Drift ${signed(drift)}`;
  $('moneyDrift').className = `badge ${drift === 0 ? 'ok' : 'bad'}`;

  $('balanceNote').textContent = snapshot.accountCount > snapshot.accounts.length
    ? `Showing first ${snapshot.accounts.length} of ${number.format(snapshot.accountCount)} accounts`
    : `${snapshot.accountCount} accounts`;

  upsertChart('balanceChart', {
    type: 'bar',
    data: {
      labels: snapshot.accounts.map((a) => `#${a.accountId}`),
      datasets: [{
        label: 'Balance (cents)',
        data: snapshot.accounts.map((a) => a.balance),
        backgroundColor: snapshot.accounts.map((a) => (a.balance < 0 ? '#e5484d' : '#3e63dd')),
      }],
    },
    options: {
      animation: false,
      maintainAspectRatio: false,
      plugins: { legend: { display: false } },
      scales: { y: { ticks: { callback: (v) => number.format(v) } } },
    },
  });
}

async function loadSummary() {
  const source = $('summarySource').value;
  const rows = await api(`/api/summary?source=${source}`);

  $('summaryEmpty').hidden = rows.length > 0;
  document.querySelector('.charts').hidden = rows.length === 0;

  const scenarios = [...new Set(rows.map((r) => r.scenario))];
  const modes = [...new Set(rows.map((r) => r.mode))].sort();
  const labels = modes.map((m) => `${m} · ${MODE_NAMES[m]}`);

  const datasets = (field) => scenarios.map((scenario) => ({
    label: scenario,
    backgroundColor: SCENARIO_COLORS[scenario] ?? '#888',
    data: modes.map((mode) => rows.find((r) => r.mode === mode && r.scenario === scenario)?.[field] ?? null),
  }));

  const barOptions = (logarithmic = false) => ({
    animation: false,
    maintainAspectRatio: false,
    scales: { y: { type: logarithmic ? 'logarithmic' : 'linear', ticks: { callback: (v) => number.format(v) } } },
  });

  upsertChart('throughputChart', { type: 'bar', data: { labels, datasets: datasets('medianCommittedTps') }, options: barOptions() });
  upsertChart('p99Chart', { type: 'bar', data: { labels, datasets: datasets('medianP99Ms') }, options: barOptions() });
  upsertChart('failedChart', { type: 'bar', data: { labels, datasets: datasets('medianFailed') }, options: barOptions() });
  upsertChart('retriesChart', {
    type: 'bar',
    data: {
      labels,
      datasets: [
        ...datasets('medianRetries').map((d) => ({ ...d, label: `${d.label} · retries` })),
        ...datasets('medianDeadlocks').map((d) => ({ ...d, label: `${d.label} · deadlocks`, backgroundColor: '#c2710c' })),
      ],
    },
    options: barOptions(),
  });

  $('summaryTable').querySelector('tbody').innerHTML = rows.map((r) => `
    <tr class="${r.consistentRuns < r.runs ? 'bad' : ''}">
      <td>${r.scenario}</td>
      <td class="l">${r.mode} · ${MODE_NAMES[r.mode]}</td>
      <td>${r.consistentRuns} / ${r.runs}</td>
      <td>${number.format(r.medianAbsMoneyDrift)}</td>
      <td>${number.format(r.medianCommitted)}</td>
      <td>${number.format(r.medianFailed)}</td>
      <td>${number.format(r.medianThroughputTps)} tx/s</td>
      <td>${number.format(r.medianCommittedTps)}</td>
      <td>${decimal.format(r.medianP99Ms)} ms</td>
    </tr>`).join('');
}

async function loadRuns() {
  const runs = await api('/api/runs?limit=20');
  $('runsTable').querySelector('tbody').innerHTML = runs.map((r) => `
    <tr class="${r.isConsistent ? '' : 'bad'}">
      <td>${r.runId}</td>
      <td>${r.executedAt}</td>
      <td class="l">${r.source}</td>
      <td class="l">${r.scenario}</td>
      <td class="l">${r.mode} · ${MODE_NAMES[r.mode]}</td>
      <td>${number.format(r.committed)}</td>
      <td>${number.format(r.rejected)}</td>
      <td>${number.format(r.failed)}</td>
      <td>${number.format(r.retries)}</td>
      <td>${number.format(r.deadlocks)}</td>
      <td>${number.format(r.throughputTps)} tx/s</td>
      <td>${number.format(r.committedTps)}</td>
      <td>${decimal.format(r.p99Ms)} ms</td>
      <td>${signed(r.moneyDrift)}</td>
      <td><span class="badge ${r.isConsistent ? 'ok' : 'bad'}">${r.isConsistent ? 'CONSISTENT' : 'CORRUPTED'}</span></td>
    </tr>`).join('');
}

function renderLastResult(r) {
  if (!r) {
    return;
  }
  $('lastResult').innerHTML = `
    <p><span class="badge ${r.isConsistent ? 'ok' : 'bad'}">${r.isConsistent ? 'CONSISTENT' : 'CORRUPTED'}</span>
       Mode ${r.mode} · ${r.strategyName} · ${r.scenario}</p>
    <div class="kv">
      <span>Committed</span><span>${number.format(r.committed)}</span>
      <span>Rejected</span><span>${number.format(r.rejected)}</span>
      <span>Failed</span><span>${number.format(r.failed)}</span>
      <span>Retries</span><span>${number.format(r.retries)}</span>
      <span>Deadlocks</span><span>${number.format(r.deadlocks)}</span>
      <span>Throughput</span><span>${number.format(r.throughputTps)} tx/s</span>
      <span>Goodput</span><span>${number.format(r.committedTps)} committed/s</span>
      <span>p99</span><span>${decimal.format(r.p99Ms)} ms</span>
      <span>Money drift</span><span>${signed(r.moneyDrift)}</span>
    </div>`;
}

function setRunning(running) {
  $('runButton').disabled = running;
  $('resetButton').disabled = running;
  $('cancelButton').disabled = !running;
}

function renderLive(status) {
  setRunning(status.running);
  renderLastResult(status.lastResult);

  const percent = status.total > 0 ? Math.min(100, (status.completed / status.total) * 100) : 0;
  $('progressBar').style.width = `${status.running || status.total > 0 ? percent : 0}%`;
  $('liveCount').textContent = status.total > 0 ? `${number.format(status.completed)} / ${number.format(status.total)}` : '';
  $('liveTps').textContent = status.running ? `${number.format(status.currentTps)} tx/s` : '–';
  $('liveStep').textContent = status.totalSteps > 0 ? `${status.step} / ${status.totalSteps}` : '–';
  $('liveLabel').textContent = status.running
    ? `Running · Mode ${status.mode} (${MODE_NAMES[status.mode]}) · ${status.scenario} · run ${status.repeatIndex}`
    : (status.cancelled ? 'Cancelled · the interrupted run was not saved' : (status.totalSteps > 0 ? 'Finished' : 'Idle'));

  $('liveError').hidden = !status.error;
  $('liveError').textContent = status.error ? `Error: ${status.error}` : '';

  if (status.running && Date.now() - lastAccountsPoll > 700) {
    lastAccountsPoll = Date.now();
    loadAccounts().catch(() => {});
  }

  if (wasRunning && !status.running) {
    refreshAll();
  }
  wasRunning = status.running;
}

function refreshAll() {
  loadAccounts().catch(showError);
  loadRuns().catch(showError);
  loadSummary().catch(showError);
}

function showError(error) {
  $('formMessage').textContent = error.message;
  $('formMessage').className = 'hint error';
}

function updateFormState() {
  const mode = $('mode').value;
  $('lockOrderField').hidden = mode !== '2';
  $('naiveWarning').hidden = !(mode === '2' && $('lockOrder').value === 'naive');
}

$('mode').addEventListener('change', updateFormState);
$('lockOrder').addEventListener('change', updateFormState);
$('summarySource').addEventListener('change', () => loadSummary().catch(showError));
$('refreshRuns').addEventListener('click', () => loadRuns().catch(showError));

$('runForm').addEventListener('submit', async (event) => {
  event.preventDefault();
  const mode = $('mode').value;
  const request = {
    mode: mode === 'all' ? null : Number(mode),
    all: mode === 'all',
    scenario: $('scenario').value,
    transfers: Number($('transfers').value),
    concurrency: Number($('concurrency').value),
    repeat: Number($('repeat').value),
    raceDelayMs: Number($('raceDelay').value),
    lockOrder: mode === '2' ? $('lockOrder').value : 'sorted',
  };

  try {
    await postJson('/api/runs', request);
    $('formMessage').textContent = 'Run started.';
    $('formMessage').className = 'hint';
  } catch (error) {
    showError(error);
  }
});

$('cancelButton').addEventListener('click', async () => {
  try {
    await postJson('/api/runs/cancel', {});
    $('formMessage').textContent = 'Cancelling…';
    $('formMessage').className = 'hint';
  } catch (error) {
    showError(error);
  }
});

$('resetButton').addEventListener('click', async () => {
  try {
    const result = await postJson('/api/reset', { scenario: $('scenario').value });
    $('formMessage').textContent = `Accounts reset (${result.scenario}).`;
    $('formMessage').className = 'hint';
    await loadAccounts();
  } catch (error) {
    showError(error);
  }
});

const events = new EventSource('/api/runs/live');
events.onmessage = (event) => renderLive(JSON.parse(event.data));
events.onerror = () => {
  $('liveLabel').textContent = 'Live connection lost, reconnecting…';
};

updateFormState();
loadHealth();
refreshAll();
