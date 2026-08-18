// ── PyIDM Chrome Extension – Popup Script ────────────────────────────

const API_BASE = 'http://127.0.0.1:19530';
const STORAGE_KEY = 'pyidm_enabled';

const urlInput    = document.getElementById('urlInput');
const pasteBtn    = document.getElementById('pasteBtn');
const sendBtn     = document.getElementById('sendBtn');
const statusDot   = document.getElementById('statusDot');
const statusText  = document.getElementById('statusText');
const downloadsHeader = document.getElementById('downloadsHeader');
const downloadCount   = document.getElementById('downloadCount');
const downloadsList   = document.getElementById('downloadsList');
const openPyidmBtn    = document.getElementById('openPyidm');
const settingsBtn     = document.getElementById('settingsBtn');

// ── Init ──────────────────────────────────────────────────────────
document.addEventListener('DOMContentLoaded', async () => {
  await checkConnection();
  await loadCurrentTab();
  await refreshDownloads();

  // Auto-refresh downloads every 3 seconds
  setInterval(refreshDownloads, 3000);
});

// ── Check PyIDM connection ────────────────────────────────────────
async function checkConnection() {
  try {
    const resp = await fetch(`${API_BASE}/status`, { method: 'GET' });
    if (resp.ok) {
      statusDot.className = 'status-dot connected';
      statusText.textContent = 'Connected';
      sendBtn.disabled = false;
      return true;
    }
  } catch { }
  statusDot.className = 'status-dot error';
  statusText.textContent = 'Disconnected';
  sendBtn.disabled = true;
  return false;
}

// ── Load current tab URL ──────────────────────────────────────────
async function loadCurrentTab() {
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (tab?.url && !tab.url.startsWith('chrome://') && !tab.url.startsWith('chrome-extension://')) {
      urlInput.value = tab.url;
      urlInput.select();
    }
  } catch { }
}

// ── Paste from clipboard ──────────────────────────────────────────
pasteBtn.addEventListener('click', async () => {
  try {
    const text = await navigator.clipboard.readText();
    if (text) {
      urlInput.value = text.trim();
      urlInput.select();
    }
  } catch {
    // Fallback: focus input so user can Ctrl+V
    urlInput.focus();
  }
});

// ── Send URL to PyIDM ─────────────────────────────────────────────
sendBtn.addEventListener('click', async () => {
  const url = urlInput.value.trim();
  if (!url) return;

  sendBtn.disabled = true;
  sendBtn.innerHTML = '<span class="btn-icon-glyph">⏳</span> Sending...';

  try {
    const resp = await fetch(`${API_BASE}/download`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ url })
    });

    const data = await resp.json();

    if (resp.ok && data.success) {
      // Show success feedback
      sendBtn.innerHTML = '<span class="btn-icon-glyph">✓</span> Download Started!';
      sendBtn.style.background = 'linear-gradient(135deg, #a6e3a1, #94e2d5)';

      setTimeout(() => {
        urlInput.value = '';
        sendBtn.innerHTML = '<span class="btn-icon-glyph">⬇</span> Send to PyIDM';
        sendBtn.style.background = '';
        sendBtn.disabled = false;
        loadCurrentTab();
        refreshDownloads();
      }, 1500);
    } else {
      throw new Error(data.error || 'Failed to start download');
    }
  } catch (err) {
    sendBtn.innerHTML = '<span class="btn-icon-glyph">✗</span> Error';
    sendBtn.style.background = 'linear-gradient(135deg, #f38ba8, #eba0ac)';

    setTimeout(() => {
      sendBtn.innerHTML = '<span class="btn-icon-glyph">⬇</span> Send to PyIDM';
      sendBtn.style.background = '';
      sendBtn.disabled = false;
    }, 2000);
  }
});

// ── Enter key sends ───────────────────────────────────────────────
urlInput.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && !sendBtn.disabled) {
    sendBtn.click();
  }
});

// ── Refresh active downloads list ─────────────────────────────────
async function refreshDownloads() {
  try {
    const resp = await fetch(`${API_BASE}/status`);
    if (!resp.ok) return;
    const data = await resp.json();

    const downloads = data.downloads || [];
    const active = downloads.filter(d =>
      d.status === 'Downloading' || d.status === 'Paused' || d.status === 'Pending'
    );

    if (active.length > 0) {
      downloadsHeader.style.display = 'flex';
      downloadCount.textContent = active.length;
      downloadsList.innerHTML = active.map(d => {
        const progress = d.progress || 0;
        const speed = d.speed ? formatBytes(d.speed) + '/s' : '';
        const statusClass = d.status.toLowerCase();
        return `
          <div class="download-item">
            <div class="dl-info">
              <div class="dl-name" title="${escapeHtml(d.fileName)}">${escapeHtml(d.fileName)}</div>
              <div class="dl-meta">${speed ? speed + ' • ' : ''}${d.eta || ''}</div>
              <div class="dl-progress-bar">
                <div class="dl-progress-fill" style="width:${progress}%"></div>
              </div>
            </div>
            <span class="dl-status ${statusClass}">${d.status}</span>
          </div>`;
      }).join('');
    } else {
      downloadsHeader.style.display = 'none';
      downloadsList.innerHTML = '';
    }
  } catch { }
}

// ── Open PyIDM ────────────────────────────────────────────────────
openPyidmBtn.addEventListener('click', () => {
  // Try to bring PyIDM window to front via native messaging or just open a page
  chrome.tabs.create({ url: 'http://127.0.0.1:19530/status' }).catch(() => {});
});

// ── Settings (placeholder) ────────────────────────────────────────
settingsBtn.addEventListener('click', () => {
  alert('PyIDM settings will open here in a future update.\n\nCurrent API port: 19530');
});

// ── Helpers ───────────────────────────────────────────────────────
function formatBytes(bytes) {
  if (bytes === 0) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  const i = Math.floor(Math.log(bytes) / Math.log(1024));
  return (bytes / Math.pow(1024, i)).toFixed(1) + ' ' + units[i];
}

function escapeHtml(str) {
  const div = document.createElement('div');
  div.textContent = str;
  return div.innerHTML;
}
