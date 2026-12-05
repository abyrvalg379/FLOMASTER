// Живой адаптер: window.flomaster = host-объект C# (AddHostObjectToScript).
// Все методы async и возвращают JSON-строки (контракт моста) — здесь парсим в объекты,
// чтобы рендер не знал, откуда данные. Маскировка async: hostObjects proxy отдаёт промисы.
// Оконные команды (minimize/close/switch) идут postMessage'ем — их нет в контракте моста.

const host = () => window.chrome?.webview?.hostObjects?.flomaster;

export function available() {
  // не только наличие хоста, но и рабочий метод: сломанный мост должен падать в мок,
  // а не оставлять пустую рамку (регистр имён проверяет смоук-чек)
  const h = host();
  return !!h && typeof h.getState === "function";
}

async function call(name, ...args) {
  const raw = await host()[name](...args);
  return raw == null || raw === "" ? null : JSON.parse(raw);
}

export const getState = () => call("getState");
export const launch = (appId, configName) => call("launch", appId, configName);
export const openFile = (path) => call("openFile", path);
export const setConfig = (name) => call("setConfig", name);
export const applyProfile = (name) => call("applyProfile", name);
export const saveProfile = (name) => call("saveProfile", name);
export const clearRecent = () => call("clearRecent");
export const resetRoles = () => call("resetRoles");
export const focusRunning = (pid) => call("focusRunning", pid);
export const closeRunning = (pid) => call("closeRunning", pid);
export const rescan = () => call("rescan");
export const addProjectRoot = () => call("addProjectRoot");
export const revealInExplorer = (path) => call("revealInExplorer", path);
export const setTheme = (name) => call("setTheme", name);

// push C# → JS: PostWebMessageAsJson, события runningChanged/stateChanged/themeChanged
export function onMessage(handler) {
  window.chrome?.webview?.addEventListener("message", (e) => handler(e.data));
}

// оконные команды мимо контракта: шапка дашборда — HTML, окно живёт в WPF
export function postWindow(cmd) {
  window.chrome?.webview?.postMessage({ window: cmd });
}
