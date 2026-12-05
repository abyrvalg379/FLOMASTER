// Мок-данные и мок-действия: дашборд живёт в браузере без хоста (fallback дизайн-режима).
// Форма данных — контракт моста (см. bridge.js): объекты, не JSON-строки.
// SVG-эмблемы DCC отдаются data URI — рендер плиток одинаков с живым режимом (PNG из C#).

const svgUri = (svg) => "data:image/svg+xml;utf8," + encodeURIComponent(svg);

const LOGOS = {
  blender: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><circle cx="24" cy="24" r="21" fill="#ea7600"/><circle cx="24" cy="24" r="11.5" fill="#265787"/><circle cx="24" cy="24" r="6" fill="#f2f0ec"/></svg>`,
  kcycles: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><circle cx="24" cy="24" r="21" fill="#3d8bff"/><circle cx="24" cy="24" r="11.5" fill="#173a66"/><circle cx="24" cy="24" r="6" fill="#f2f0ec"/></svg>`,
  maya: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><defs><linearGradient id="lg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#37c5ab"/><stop offset="1" stop-color="#0696d7"/></linearGradient></defs><rect width="48" height="48" rx="11" fill="url(#lg)"/><path d="M13 34V14l11 12 11-12v20" stroke="#fff" stroke-width="4.5" fill="none" stroke-linecap="round" stroke-linejoin="round"/></svg>`,
  houdini: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" rx="11" fill="#f26722"/><path d="M15 12v24M33 12v24M15 24h18" stroke="#fff" stroke-width="6" stroke-linecap="round" fill="none"/></svg>`,
  nuke: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" rx="11" fill="#ffc20e"/><path d="M15 36V12l18 24V12" stroke="#1d1d1d" stroke-width="5.5" fill="none" stroke-linecap="round" stroke-linejoin="round"/></svg>`,
  substance: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" rx="11" fill="#17352a"/><text x="24" y="31" text-anchor="middle" font-family="Segoe UI,system-ui,sans-serif" font-size="17" font-weight="800" fill="#6cc24a">Pt</text></svg>`,
  unreal: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" rx="11" fill="#262626"/><circle cx="24" cy="24" r="14.5" fill="none" stroke="#e8e6e3" stroke-width="2.5"/><text x="24" y="30.5" text-anchor="middle" font-family="Segoe UI,system-ui,sans-serif" font-size="15" font-weight="700" fill="#e8e6e3">U</text></svg>`,
};

// Даты файлов — epoch ms: сортировка Date работает и в моке, и на живых данных одинаково
const day = 86400000;
const now = Date.now();
const d = (daysAgo) => now - daysAgo * day;

const state = {
  apps: [
    { id: "blender-5.2", name: "Blender 5.2", exe: "blender.exe", badge: "", icon: svgUri(LOGOS.blender) },
    { id: "blender-5.3", name: "Blender 5.3", exe: "blender.exe", badge: "", icon: svgUri(LOGOS.blender) },
    { id: "kcycles-5.20", name: "K-Cycles_2026_5.20", exe: "blender.exe", badge: "", icon: svgUri(LOGOS.kcycles) },
    { id: "maya-2025", name: "Maya 2025", exe: "maya.exe", badge: "", icon: svgUri(LOGOS.maya) },
    { id: "painter-12", name: "Adobe Substance 3D Painter 12.1.0", exe: "Adobe Substance 3D Painter.exe", badge: "", icon: svgUri(LOGOS.substance) },
    { id: "houdini-21", name: "Houdini 21.0.792", exe: "houdini.exe", badge: "", icon: svgUri(LOGOS.houdini) },
    { id: "nukex-17", name: "NukeX 17.1v2", exe: "Nuke17.1.exe", badge: "X MODE", icon: svgUri(LOGOS.nuke) },
    { id: "nuke-17", name: "Nuke 17.1v2", exe: "Nuke17.1.exe", badge: "", icon: svgUri(LOGOS.nuke) },
    { id: "unreal", name: "Unreal Engine", exe: "UnrealEditor.exe", badge: "", icon: svgUri(LOGOS.unreal) },
  ],
  roots: [{
    name: "MIG",
    files: [
      { path: "MIG/aircraft_turntable_scene.blend", name: "aircraft_turntable_scene.blend", size: 184 * 1048576, mtime: d(3) },
      { path: "MIG/mig_white.blend", name: "mig_white.blend", size: 96 * 1048576, mtime: d(4) },
      { path: "MIG/static_render_mig.blend", name: "static_render_mig.blend", size: 112 * 1048576, mtime: d(5) },
      { path: "MIG/characters_polivanov_rig_with_helmet_v003.ma", name: "characters_polivanov_rig_with_helmet_v003.ma", size: 41 * 1048576, mtime: d(7) },
      { path: "MIG/german_pilot_rig_rig_Pilot_German.ma", name: "german_pilot_rig_rig_Pilot_German.ma", size: 38 * 1048576, mtime: d(8) },
      { path: "MIG/ju_88_bombay_rig_rig_Ju_88_bombay.ma", name: "ju_88_bombay_rig_rig_Ju_88_bombay.ma", size: 29 * 1048576, mtime: d(10) },
      { path: "MIG/messer_109_rig_rig_Messer_109.ma", name: "messer_109_rig_rig_Messer_109.ma", size: 33 * 1048576, mtime: d(11) },
      { path: "MIG/mig_green_gurin_rig_v001.ma", name: "mig_green_gurin_rig_v001.ma", size: 36 * 1048576, mtime: d(13) },
      { path: "MIG/mig_green_polivanov_v001.ma", name: "mig_green_polivanov_v001.ma", size: 35 * 1048576, mtime: d(13) },
      { path: "MIG/mig_white_rig_rig_Mig3.ma", name: "mig_white_rig_rig_Mig3.ma", size: 37 * 1048576, mtime: d(15) },
      { path: "MIG/polivanov_rig_rig_Polivanov_Glasses.ma", name: "polivanov_rig_rig_Polivanov_Glasses.ma", size: 31 * 1048576, mtime: d(17) },
      { path: "MIG/polivanov_rig_with_helmet_rig_Polivanov_Helmet.ma", name: "polivanov_rig_with_helmet_rig_Polivanov_Helmet.ma", size: 44 * 1048576, mtime: d(17) },
      { path: "MIG/p_39_airacobra_rig_rig_Aircobra.ma", name: "p_39_airacobra_rig_rig_Aircobra.ma", size: 28 * 1048576, mtime: d(20) },
      { path: "MIG/vehicles_he_111_rig_v014.ma", name: "vehicles_he_111_rig_v014.ma", size: 52 * 1048576, mtime: d(21) },
      { path: "MIG/vehicles_mig_cabin_rig_v003.ma", name: "vehicles_mig_cabin_rig_v003.ma", size: 26 * 1048576, mtime: d(23) },
      { path: "MIG/volf_rig_rig_Volf_rig.ma", name: "volf_rig_rig_Volf_rig.ma", size: 24 * 1048576, mtime: d(25) },
      { path: "MIG/yak04_zosya_rig_rig_Yak3.ma", name: "yak04_zosya_rig_rig_Yak3.ma", size: 30 * 1048576, mtime: d(27) },
      { path: "MIG/yak_cabin_rig_rig_Yak_Cabin.ma", name: "yak_cabin_rig_rig_Yak_Cabin.ma", size: 19 * 1048576, mtime: d(30) },
      { path: "MIG/yamshikova_rig_rig_Yamshikova_rig.ma", name: "yamshikova_rig_rig_Yamshikova_rig.ma", size: 27 * 1048576, mtime: d(32) },
      { path: "MIG/zosya_rig_rig_Zosya_rig.ma", name: "zosya_rig_rig_Zosya_rig.ma", size: 25 * 1048576, mtime: d(34) },
      { path: "MIG/mig_white.spp", name: "mig_white.spp", size: 310 * 1048576, mtime: d(6) },
    ],
  }],
  recent: [
    { path: "MIG/static_render_mig.blend", lastOpened: d(1) },
    { path: "MIG/mig_white.blend", lastOpened: d(1) - 3600000 },
  ],
  roles: [
    { key: "scene_linear", value: "acescg", isOverride: false },
    { key: "rendering", value: "acescg", isOverride: false },
    { key: "data", value: "raw", isOverride: false },
    { key: "default_byte", value: "raw", isOverride: false },
    { key: "texture_paint", value: "Utility - sRGB - Texture", isOverride: false },
    { key: "reference", value: "raw", isOverride: true },
  ],
  configs: [
    { name: "ACES 1.2", builtin: false, active: true },
    { name: "ACES 1.3", builtin: true, active: false },
    { name: "ACES 2.0 Studio", builtin: true, active: false },
    { name: "studio-config-v1.ocio", builtin: false, active: false },
  ],
  profiles: [
    { name: "MIG · lookdev", preset: "Blender 5.3", ocio: "ACES 1.3" },
    { name: "comp · NukeX", preset: "NukeX 17.1v2", ocio: "ACES 1.2" },
  ],
  running: [
    { pid: 21844, name: "Blender 5.3" },
    { pid: 17320, name: "NukeX 17.1v2" },
  ],
  settings: { theme: "blender", topmost: true, version: "2.7.1" },
  tokens: {}, // живой мост отдаёт токены темы; в моке остаётся дефолтная палитра CSS
};

export async function getState() {
  // глубокая копия: живой мост каждый раз отдаёт свежий снимок, мок повторяет контракт
  return JSON.parse(JSON.stringify(state));
}

export async function launch(appId, configName) {
  return `Launch: ${appId} · OCIO: ${configName}`;
}
export async function openFile(path) { return `Open: ${path}`; }

export async function setConfig(name) {
  for (const c of state.configs) c.active = c.name === name;
  return `OCIO config: ${name}`;
}

export async function applyProfile(name) {
  const p = state.profiles.find((x) => x.name === name);
  if (p) await setConfig(p.ocio);
  return `Profile applied: ${name}`;
}

export async function saveProfile(name) {
  state.profiles.push({ name, preset: state.apps[0]?.name ?? "", ocio: activeConfig() });
  return "Profile saved";
}

export async function clearRecent() {
  state.recent.length = 0;
  return "Recent cleared — секция скрылась";
}

export async function resetRoles() {
  for (const r of state.roles) r.isOverride = false;
  return "Roles reset to config";
}

export async function focusRunning(pid) {
  return `Focus: ${state.running.find((r) => r.pid === pid)?.name ?? pid}`;
}

export async function closeRunning(pid) {
  const r = state.running.find((x) => x.pid === pid);
  state.running = state.running.filter((x) => x.pid !== pid);
  return `Closed: ${r?.name ?? pid}`;
}

export async function rescan() { return "Rescan DCC installs"; }
export async function addProjectRoot() { return "Add project folder…"; }
export async function revealInExplorer(path) { return `Reveal: ${path}`; }

export async function setTheme(name) {
  state.settings.theme = name;
  return `Theme: ${name}`;
}

export function activeConfig() {
  return state.configs.find((c) => c.active)?.name ?? "";
}
