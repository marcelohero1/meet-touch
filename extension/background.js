// Recebe os atalhos globais, acompanha as reuniões abertas e fala com a ponte do touchpad.

const BRIDGE_URL = "ws://127.0.0.1:51888/";
const BRIDGE_RETRY_MS = 5000;

const meetings = new Map();
let bridge = null;
let bridgeRetryAt = 0;

async function findMeetTabs() {
  const tabs = await chrome.tabs.query({ url: "https://meet.google.com/*" });
  // Com mais de uma aba, tenta primeiro a que está tocando áudio.
  return tabs.sort((a, b) => Number(Boolean(b.audible)) - Number(Boolean(a.audible)));
}

async function showStatus(text, title) {
  await chrome.action.setBadgeBackgroundColor({ color: "#C5221F" });
  await chrome.action.setBadgeText({ text });
  await chrome.action.setTitle({ title });
}

async function clearStatus() {
  await chrome.action.setBadgeText({ text: "" });
  await chrome.action.setTitle({ title: "Meet Touch Controls" });
}

async function handleCommand(command) {
  const tabs = await findMeetTabs();
  if (tabs.length === 0) {
    await showStatus("!", "Nenhuma aba do Meet encontrada neste perfil do Chrome");
    return;
  }

  let answered = 0;
  for (const tab of tabs) {
    try {
      const result = await chrome.tabs.sendMessage(tab.id, { command });
      answered += 1;
      if (result && result.ok) {
        await clearStatus();
        return;
      }
    } catch {
      // A aba foi aberta antes de a extensão ser instalada ou recarregada.
    }
  }

  if (answered > 0) {
    await showStatus("?", `Controle não encontrado: ${command} (${tabs.length} aba(s) do Meet)`);
  } else {
    await showStatus("!", "Recarregue a aba do Meet");
  }
}

function activeMeeting() {
  for (const meeting of meetings.values()) {
    if (meeting.state && meeting.state.inCall) return meeting;
  }
  return null;
}

function handleBridgeMessage(event) {
  const message = JSON.parse(event.data);
  const meeting = activeMeeting();
  if (message.type === "press" && meeting) {
    meeting.port.postMessage({ type: "press", command: message.command });
  }
}

function connectBridge() {
  if (bridge || Date.now() < bridgeRetryAt) return;
  bridgeRetryAt = Date.now() + BRIDGE_RETRY_MS;

  const socket = new WebSocket(BRIDGE_URL);
  bridge = socket;
  socket.onopen = sendState;
  socket.onmessage = handleBridgeMessage;
  socket.onclose = () => {
    if (bridge === socket) bridge = null;
  };
}

function sendState() {
  const meeting = activeMeeting();
  if (!bridge || bridge.readyState !== WebSocket.OPEN) {
    if (meeting) connectBridge();
    return;
  }
  const state = meeting ? meeting.state : {};
  bridge.send(
    JSON.stringify({
      type: "state",
      inCall: Boolean(meeting),
      mic: state.mic ?? null,
      camera: state.camera ?? null,
    }),
  );
}

chrome.commands.onCommand.addListener(handleCommand);

chrome.runtime.onConnect.addListener((port) => {
  if (port.name !== "meet" || !port.sender || !port.sender.tab) return;

  const tabId = port.sender.tab.id;
  meetings.set(tabId, { port, state: null });

  port.onMessage.addListener((message) => {
    if (message.type !== "state") return;
    meetings.set(tabId, { port, state: message });
    sendState();
  });

  port.onDisconnect.addListener(() => {
    meetings.delete(tabId);
    sendState();
  });
});
