// ── PyIDM Chrome Extension – Background Service Worker ───────────────
// Intercepts downloads and optionally redirects them to PyIDM.

const API_BASE = 'http://127.0.0.1:19530';
const STORAGE_KEY = 'pyidm_intercept_enabled';

// ── Intercept downloads ───────────────────────────────────────────
chrome.downloads.onDeterminingFilename.addListener((delta, suggest) => {
  // Check if interception is enabled
  chrome.storage.local.get(STORAGE_KEY, (result) => {
    const enabled = result[STORAGE_KEY] !== false; // default: enabled
    if (!enabled) {
      suggest(); // let Chrome handle it normally
      return;
    }

    // Skip tiny files, chrome-extension://, blob:, data: URLs
    const url = delta.url || '';
    if (url.startsWith('chrome-extension://') ||
        url.startsWith('blob:') ||
        url.startsWith('data:')) {
      suggest();
      return;
    }

    // Send to PyIDM via HTTP API
    sendToPyIDM(url, delta.filename);

    // Cancel the Chrome-native download
    chrome.downloads.cancel(delta.id);
  });
});

// ── Send URL to PyIDM API ─────────────────────────────────────────
async function sendToPyIDM(url, filename) {
  try {
    const body = { url };
    if (filename) body.filename = filename;

    const resp = await fetch(`${API_BASE}/download`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body)
    });

    if (resp.ok) {
      console.log(`[PyIDM] Download sent: ${filename || url}`);
    } else {
      console.warn(`[PyIDM] Failed to send download: ${resp.status}`);
    }
  } catch (err) {
    console.warn(`[PyIDM] Could not connect to PyIDM: ${err.message}`);
  }
}

// ── Context menu: "Download with PyIDM" ───────────────────────────
chrome.runtime.onInstalled.addListener(() => {
  chrome.contextMenus.create({
    id: 'pyidm-download',
    title: 'Download with PyIDM',
    contexts: ['link', 'page', 'selection']
  });

  // Set default settings
  chrome.storage.local.get(STORAGE_KEY, (result) => {
    if (result[STORAGE_KEY] === undefined) {
      chrome.storage.local.set({ [STORAGE_KEY]: true });
    }
  });
});

chrome.contextMenus.onClicked.addListener((info, tab) => {
  let url = '';

  if (info.menuItemId === 'pyidm-download') {
    if (info.linkUrl) {
      url = info.linkUrl;
    } else if (info.selectionText && isValidUrl(info.selectionText.trim())) {
      url = info.selectionText.trim();
    } else if (tab?.url) {
      url = tab.url;
    }

    if (url) {
      sendToPyIDM(url, getFilenameFromUrl(url));
    }
  }
});

// ── Keyboard shortcut: Alt+D to send current page ─────────────────
chrome.commands?.onCommand?.addListener((command) => {
  if (command === 'send-to-pyidm') {
    chrome.tabs.query({ active: true, currentWindow: true }, (tabs) => {
      if (tabs[0]?.url) {
        sendToPyIDM(tabs[0].url, getFilenameFromUrl(tabs[0].url));
      }
    });
  }
});

// ── Helpers ───────────────────────────────────────────────────────
function isValidUrl(str) {
  try {
    new URL(str);
    return true;
  } catch {
    return false;
  }
}

function getFilenameFromUrl(url) {
  try {
    const pathname = new URL(url).pathname;
    const segments = pathname.split('/');
    const last = segments[segments.length - 1];
    return last || 'download';
  } catch {
    return 'download';
  }
}
