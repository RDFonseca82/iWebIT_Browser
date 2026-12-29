const nativeHostName = "com.iwebit.webcontrol";
let nativePort = null;
const activeTabs = new Map();
let focusedWindowId = chrome.windows.WINDOW_ID_NONE;

function connectNativeHost() {
  if (nativePort) return nativePort;
  try {
    nativePort = chrome.runtime.connectNative(nativeHostName);
    nativePort.onDisconnect.addListener(() => {
      nativePort = null;
    });
  } catch {
    nativePort = null;
  }
  return nativePort;
}

function domainFromUrl(url) {
  try {
    const parsed = new URL(url);
    if (!["http:", "https:"].includes(parsed.protocol)) return null;
    return parsed.hostname.toLowerCase();
  } catch {
    return null;
  }
}

function detectBrowserFamily() {
  const userAgent = navigator.userAgent || "";
  if (userAgent.includes("Edg/")) return "edge";
  if (userAgent.includes("Firefox/")) return "firefox";
  return "chrome";
}

function sendEvent(event) {
  const port = connectNativeHost();
  if (port) {
    port.postMessage({
      browserFamily: event.browserFamily || detectBrowserFamily(),
      ...event
    });
  }
}

function nowIso() {
  return new Date().toISOString();
}

async function captureOpenTabs() {
  try {
    const tabs = await chrome.tabs.query({});
    const activeTab = tabs.find((tab) => tab.active && Number.isInteger(tab.windowId));
    if (activeTab) focusedWindowId = activeTab.windowId;

    for (const tab of tabs) {
      if (!Number.isInteger(tab.id) || !Number.isInteger(tab.windowId) || !tab.url) continue;

      const domain = domainFromUrl(tab.url);
      if (!domain) continue;

      beginActiveTab(tab.id, tab.windowId, tab.url);
      sendEvent({
        eventId: crypto.randomUUID(),
        type: "navigation_committed",
        occurredAt: nowIso(),
        domain,
        decision: "unknown",
        browserVersion: "unknown",
        extensionVersion: chrome.runtime.getManifest().version,
        reason: "extension_started"
      });
    }
  } catch {
    // The browser may still be restoring its sessions during startup.
  }
}

function beginActiveTab(tabId, windowId, url) {
  const domain = domainFromUrl(url);
  if (!domain) return;
  activeTabs.set(tabId, { windowId, domain, startedAt: Date.now() });
}

function endActiveTab(tabId, reason) {
  const current = activeTabs.get(tabId);
  if (!current) return;

  const activeSeconds = Math.max(0, Math.round((Date.now() - current.startedAt) / 1000));
  sendEvent({
    eventId: crypto.randomUUID(),
    type: "tab_deactivated",
    occurredAt: nowIso(),
    domain: current.domain,
    decision: "unknown",
    browserVersion: "unknown",
    extensionVersion: chrome.runtime.getManifest().version,
    activeSeconds,
    reason
  });
  activeTabs.delete(tabId);
}

chrome.webNavigation.onCommitted.addListener((details) => {
  if (details.frameId !== 0) return;
  const domain = domainFromUrl(details.url);
  if (!domain) return;

  if (activeTabs.has(details.tabId)) endActiveTab(details.tabId, "navigation");
  beginActiveTab(details.tabId, focusedWindowId, details.url);

  sendEvent({
    eventId: crypto.randomUUID(),
    type: "navigation_committed",
    occurredAt: nowIso(),
    domain,
    decision: "unknown",
    browserVersion: "unknown",
    extensionVersion: chrome.runtime.getManifest().version
  });
});

chrome.tabs.onActivated.addListener(async ({ tabId, windowId }) => {
  for (const [currentTabId, current] of activeTabs) {
    if (current.windowId === windowId && currentTabId !== tabId) {
      endActiveTab(currentTabId, "tab_changed");
    }
  }

  try {
    const tab = await chrome.tabs.get(tabId);
    if (tab.url) beginActiveTab(tabId, windowId, tab.url);
  } catch {
    // The tab may have closed before it could be read.
  }
});

chrome.windows.onFocusChanged.addListener((windowId) => {
  if (focusedWindowId !== chrome.windows.WINDOW_ID_NONE && windowId !== focusedWindowId) {
    for (const [tabId, current] of activeTabs) {
      if (current.windowId === focusedWindowId) endActiveTab(tabId, "window_unfocused");
    }
  }
  focusedWindowId = windowId;
});

chrome.tabs.onRemoved.addListener((tabId) => endActiveTab(tabId, "tab_closed"));

chrome.downloads.onCreated.addListener((download) => {
  sendEvent({
    eventId: crypto.randomUUID(),
    type: "download_started",
    occurredAt: nowIso(),
    domain: download.url ? domainFromUrl(download.url) : null,
    decision: "unknown",
    browserVersion: "unknown",
    extensionVersion: chrome.runtime.getManifest().version
  });
});

sendEvent({
  eventId: crypto.randomUUID(),
  type: "extension_state",
  occurredAt: nowIso(),
  domain: null,
  decision: "allowed",
  browserVersion: "unknown",
  extensionVersion: chrome.runtime.getManifest().version
});

captureOpenTabs();