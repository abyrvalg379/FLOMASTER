// Общий интерфейс данных дашборда: живой мост (WebView2) или мок для браузера.
// main.js знает только этот модуль — смена источника не трогает рендер.
import * as mock from "./mock.js";
import * as bridge from "./bridge.js";

const impl = bridge.available() ? bridge : mock;
export const live = bridge.available();

export const getState = () => impl.getState();
export const launch = (appId, configName) => impl.launch(appId, configName);
export const openFile = (path) => impl.openFile(path);
export const setConfig = (name) => impl.setConfig(name);
export const applyProfile = (name) => impl.applyProfile(name);
export const saveProfile = (name) => impl.saveProfile(name);
export const clearRecent = () => impl.clearRecent();
export const resetRoles = () => impl.resetRoles();
export const focusRunning = (pid) => impl.focusRunning(pid);
export const closeRunning = (pid) => impl.closeRunning(pid);
export const rescan = () => impl.rescan();
export const addProjectRoot = () => impl.addProjectRoot();
export const revealInExplorer = (path) => impl.revealInExplorer(path);
export const setTheme = (name) => impl.setTheme(name);

// push-события хоста; в моке подписок нет — UI обновляется после своих же действий
const listeners = { runningChanged: [], stateChanged: [], themeChanged: [] };

export function on(event, cb) {
  (listeners[event] ??= []).push(cb);
}

export function emit(event, payload) {
  for (const cb of listeners[event] ?? []) cb(payload);
}

if (live) {
  bridge.onMessage((msg) => {
    // хост шлёт { event: "runningChanged", … } — диспатчим по имени события
    if (msg && typeof msg === "object" && listeners[msg.event]) emit(msg.event, msg);
  });
}

// оконные команды шапки (вне контракта моста)
export function windowCmd(cmd) {
  if (live) bridge.postWindow(cmd);
}

// токены темы живут в CSS-переменных — C# присылает их объектом { "--bg": "#…", … }
export function applyThemeTokens(tokens) {
  if (!tokens || typeof tokens !== "object") return;
  for (const [k, v] of Object.entries(tokens)) {
    if (k.startsWith("--")) document.documentElement.style.setProperty(k, v);
  }
}
