// Localiza os botões da reunião, aciona os controles e informa o estado da chamada.
// O Meet costuma incluir o atalho no rótulo do botão em qualquer idioma,
// então ele é testado antes do texto em português e inglês.

const NO_SHORTCUT = /(?!)/;

const CONTROLS = {
  "toggle-mic": {
    shortcut: /ctrl\s*\+\s*d\b/i,
    label: /microfone|microphone/i,
    key: { key: "d", code: "KeyD", keyCode: 68, ctrlKey: true },
  },
  "toggle-camera": {
    shortcut: /ctrl\s*\+\s*e\b/i,
    label: /c[âa]mera|camera/i,
    key: { key: "e", code: "KeyE", keyCode: 69, ctrlKey: true },
  },
  "toggle-chat": {
    shortcut: /ctrl\s*\+\s*alt\s*\+\s*c\b/i,
    label: /chat|mensagens/i,
    key: { key: "c", code: "KeyC", keyCode: 67, ctrlKey: true, altKey: true },
  },
  "toggle-hand": {
    shortcut: /ctrl\s*\+\s*alt\s*\+\s*h\b/i,
    label: /levantar a m[ãa]o|abaixar a m[ãa]o|baixar a m[ãa]o|raise hand|lower hand/i,
    key: { key: "h", code: "KeyH", keyCode: 72, ctrlKey: true, altKey: true },
  },
  "toggle-share": {
    shortcut: NO_SHORTCUT,
    label: /apresentar|compartilhar (a )?tela|present now|share screen/i,
  },
};

// Botões vizinhos, como as opções de áudio, também citam "microfone" e "câmera".
const NOT_A_TOGGLE = /configura|settings|op[çc][õo]es|options|mais |more /i;
const LEAVE_CALL = /sair da chamada|deixar a chamada|encerrar (a )?chamada|leave call|end call/i;
const TURN_OFF = /desativar|desligar|turn off/i;

const STATE_DEBOUNCE_MS = 250;
const HEARTBEAT_MS = 15000;
const RECONNECT_MS = 1000;

function describe(element) {
  return [
    element.getAttribute("aria-label"),
    element.getAttribute("data-tooltip"),
  ]
    .filter(Boolean)
    .join(" ");
}

function isUsable(element) {
  return (
    !element.disabled &&
    element.getAttribute("aria-disabled") !== "true" &&
    element.getClientRects().length > 0
  );
}

function usableButtons(root = document) {
  return [...root.querySelectorAll('button, [role="button"]')].filter(isUsable);
}

function findControl(control, root = document) {
  const buttons = usableButtons(root);
  const labeled = buttons.filter((button) => {
    const text = describe(button);
    return control.label.test(text) && !NOT_A_TOGGLE.test(text);
  });
  return (
    buttons.find((button) => control.shortcut.test(describe(button))) ||
    labeled.find((button) => button.hasAttribute("data-is-muted")) ||
    labeled[0] ||
    null
  );
}

function pressShortcut(control) {
  if (!control.key) return;
  const event = new KeyboardEvent("keydown", {
    ...control.key,
    bubbles: true,
    cancelable: true,
  });
  document.body.dispatchEvent(event);
}

function runCommand(command) {
  const control = CONTROLS[command];
  if (!control) return { ok: false, reason: "unknown-command" };

  const button = findControl(control);
  if (button) {
    button.click();
    return { ok: true, method: "button" };
  }

  // Sem botão visível, não há como confirmar o efeito do atalho simulado.
  pressShortcut(control);
  return { ok: false, reason: "button-not-found" };
}

function isInCall() {
  return usableButtons().some(
    (button) => LEAVE_CALL.test(describe(button)) || button.textContent.includes("call_end"),
  );
}

function readToggle(command) {
  const button = findControl(CONTROLS[command]);
  if (!button) return null;
  if (button.hasAttribute("data-is-muted")) {
    return button.getAttribute("data-is-muted") === "false";
  }
  return TURN_OFF.test(describe(button));
}

function readState() {
  return {
    type: "state",
    inCall: isInCall(),
    mic: readToggle("toggle-mic"),
    camera: readToggle("toggle-camera"),
  };
}

let port = null;
let lastPublished = "";
let publishTimer = null;

function publish(force) {
  if (!port) return;
  const state = readState();
  const text = JSON.stringify(state);
  if (!force && text === lastPublished) return;
  lastPublished = text;
  port.postMessage(state);
}

function schedulePublish() {
  if (publishTimer !== null) return;
  publishTimer = setTimeout(() => {
    publishTimer = null;
    publish(false);
  }, STATE_DEBOUNCE_MS);
}

function connect() {
  try {
    port = chrome.runtime.connect({ name: "meet" });
  } catch {
    // A extensão foi recarregada. A aba precisa ser atualizada.
    port = null;
    return;
  }

  port.onMessage.addListener((message) => {
    if (message.type === "press") runCommand(message.command);
  });
  port.onDisconnect.addListener(() => {
    port = null;
    setTimeout(connect, RECONNECT_MS);
  });
  publish(true);
}

if (typeof chrome !== "undefined" && chrome.runtime && chrome.runtime.onMessage) {
  chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
    sendResponse(runCommand(message.command));
  });

  connect();
  setInterval(() => publish(true), HEARTBEAT_MS);
  new MutationObserver(schedulePublish).observe(document.documentElement, {
    subtree: true,
    childList: true,
    attributes: true,
    attributeFilter: ["aria-label", "data-is-muted", "data-tooltip"],
  });
}
