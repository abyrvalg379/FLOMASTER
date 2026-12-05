// FLOMASTER dashboard — рендер и события. Данные/действия — через data.js
// (живой мост WebView2 или мок); в моке любое действие даёт тост, как в концепте.
import * as D from "./data.js";

const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];

let state = { sort: "app", query: "" };
let data = null; // снимок getState()

/* ---------------- тост ---------------- */
const toastEl = $("#toast");
let toastTimer;
function toast(msg) {
  if (!msg) return;
  toastEl.textContent = msg;
  toastEl.classList.add("show");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toastEl.classList.remove("show"), 2200);
}

// действие → мост/мок → тост с результатом (мок возвращает строку, хост — {message})
async function act(fn) {
  try {
    const res = await fn();
    toast(typeof res === "string" ? res : res?.message ?? "");
  } catch (e) {
    toast(`Error: ${e.message ?? e}`);
  }
  await refresh();
}

/* ---------------- форматирование ---------------- */
function hiliteVersion(name) {
  return name.replace(/(_v\d+)(?=\.|_)/g, `<span class="vsn">$1</span>`);
}
function extOf(f) { return f.slice(f.lastIndexOf(".") + 1); }
function fmtSize(bytes) {
  const mb = bytes / 1048576;
  return mb >= 1 ? `${Math.round(mb)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
}
function fmtDate(ms) {
  const dt = new Date(ms);
  return `${String(dt.getDate()).padStart(2, "0")}.${String(dt.getMonth() + 1).padStart(2, "0")}`;
}
function fmtTime(ms) {
  const dt = new Date(ms);
  const today = new Date(); today.setHours(0, 0, 0, 0);
  const hm = `${String(dt.getHours()).padStart(2, "0")}:${String(dt.getMinutes()).padStart(2, "0")}`;
  if (ms >= today.getTime()) return `сегодня ${hm}`;
  if (ms >= today.getTime() - 86400000) return `вчера ${hm}`;
  return fmtDate(ms);
}

/* ---------------- приложения ---------------- */
function renderApps() {
  const q = state.query;
  const box = $("#tiles");
  box.innerHTML = "";
  let visible = 0;
  for (const a of data.apps) {
    const b = document.createElement("button");
    b.className = "tile";
    b.title = `Launch ${a.name}`;
    b.innerHTML = `
      ${a.badge ? `<span class="app-badge">${a.badge}</span>` : ""}
      <span class="app-logo"><img src="${a.icon}" alt="" width="38" height="38"></span>
      <span class="tile-txt">
        <span class="app-name">${a.name}</span>
        <span class="app-exe">${a.exe}</span>
      </span>`;
    if (q && !a.name.toLowerCase().includes(q)) b.hidden = true; else visible++;
    b.addEventListener("click", () => {
      // выбор плитки: оранжевая засечка — последний запущенный app на виду
      for (const t of box.querySelectorAll(".tile.selected")) t.classList.remove("selected");
      b.classList.add("selected");
      act(() => D.launch(a.id, activeConfigName()));
    });
    box.append(b);
  }
  $("#appsCount").textContent = `${visible}/${data.apps.length}`;
}

/* ---------------- проекты ---------------- */
// сортировка кликом чипа — на JS по name/mtime (size только отображение)
function projectRows() {
  const rows = [];
  for (const root of data.roots) {
    for (const f of root.files) rows.push({ ...f, root: root.name });
  }
  if (state.sort === "az") rows.sort((x, y) => x.name.localeCompare(y.name));
  if (state.sort === "date") rows.sort((x, y) => y.mtime - x.mtime);
  return rows;
}

function renderProjects() {
  const q = state.query;
  const list = $("#projList");
  list.innerHTML = "";
  let visible = 0;
  // группировка по корню: при сортировке «Apps» корни держим вместе, иначе — один общий список
  const groups = state.sort === "app"
    ? data.roots.map((r) => ({ name: r.name, files: r.files }))
    : [{ name: "", files: projectRows() }];
  for (const g of groups) {
    if (g.name) {
      const lbl = document.createElement("div");
      lbl.className = "group-label";
      lbl.textContent = g.name;
      list.append(lbl);
    }
    for (const p of g.files) {
      if (q && !p.name.toLowerCase().includes(q)) continue;
      visible++;
      const b = document.createElement("button");
      b.className = "proj-row";
      b.title = p.path;
      b.innerHTML = `
        <span class="ftype">${extOf(p.name)}</span>
        <span class="fname">${hiliteVersion(p.name)}</span>
        <span class="fmeta">${fmtSize(p.size)}</span>
        <span class="fdate">${fmtDate(p.mtime)}</span>`;
      b.addEventListener("click", () => act(() => D.openFile(p.path)));
      list.append(b);
    }
  }
  if (!visible) list.innerHTML = `<div class="empty-state">Ничего не найдено по «${state.query}»</div>`;
  $("#projCount").textContent = `${visible} файлов`;
}

$$(".sort-chip").forEach(ch => ch.addEventListener("click", () => {
  state.sort = ch.dataset.sort;
  $$(".sort-chip").forEach(c => c.setAttribute("aria-pressed", String(c === ch)));
  renderProjects();
}));

/* ---------------- running ---------------- */
function renderRunning() {
  const running = data.running;
  const box = $("#runList");
  box.innerHTML = "";
  $("#runCount").textContent = running.length || "";
  if (!running.length) {
    box.innerHTML = `<div class="empty-state" style="padding:12px">Нет запущенных приложений</div>`;
  }
  for (const r of running) {
    const row = document.createElement("div");
    row.className = "run-row";
    row.innerHTML = `
      <span class="live-dot"></span>
      <span class="r-name">${r.name}</span>
      <span class="r-pid">pid ${r.pid}</span>
      <button class="run-act" data-act="focus" title="Фокус на окно" aria-label="Focus ${r.name}">
        <svg viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.4"><path d="M2 5V2h3M10 7v3H7M2 2l3.5 3.5M10 10L6.5 6.5"/></svg>
      </button>
      <button class="run-act" data-act="kill" title="Закрыть" aria-label="Close ${r.name}">
        <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.4"><line x1="1.5" y1="1.5" x2="8.5" y2="8.5"/><line x1="8.5" y1="1.5" x2="1.5" y2="8.5"/></svg>
      </button>`;
    row.querySelector('[data-act="focus"]').addEventListener("click", () => act(() => D.focusRunning(r.pid)));
    row.querySelector('[data-act="kill"]').addEventListener("click", () => act(() => D.closeRunning(r.pid)));
    box.append(row);
  }
  $("#runningChip").hidden = !running.length;
  if (running.length) $("#runningChipText").textContent = running[0].name;
}
$("#runningChip").addEventListener("click", () => {
  const pid = data.running[0]?.pid;
  if (pid) act(() => D.focusRunning(pid));
});

/* ---------------- профили ---------------- */
function renderProfiles() {
  const profiles = data.profiles;
  const list = $("#profList");
  $("#profCount").textContent = profiles.length || "";
  if (!profiles.length) {
    $("#profEmpty").hidden = false;
    list.hidden = true;
    return;
  }
  $("#profEmpty").hidden = true;
  list.hidden = false;
  list.innerHTML = "";
  for (const p of profiles) {
    const b = document.createElement("button");
    b.className = "profile-row";
    b.innerHTML = `<b>${p.name}</b><span class="p-meta">${p.preset} · ${p.ocio}</span>`;
    b.addEventListener("click", () => act(() => D.applyProfile(p.name)));
    list.append(b);
  }
  const add = document.createElement("button");
  add.className = "profile-row";
  add.innerHTML = `<span class="p-meta">+ Save current as profile</span>`;
  add.addEventListener("click", openCreateProfile);
  list.append(add);
}

// имя нового профиля: prompt в WebView2 не работает — инлайн-инпут в карточке Profiles
function openCreateProfile() {
  $("#profCreateRow").hidden = false;
  $("#profNameInput").focus();
}
async function submitCreateProfile() {
  const name = $("#profNameInput").value.trim();
  if (!name) return;
  $("#profCreateRow").hidden = true;
  $("#profNameInput").value = "";
  await act(() => D.saveProfile(name));
}
$("#profCreate").addEventListener("click", openCreateProfile);
$("#profSave").addEventListener("click", submitCreateProfile);
$("#profNameInput").addEventListener("keydown", (e) => {
  if (e.key === "Enter") submitCreateProfile();
  if (e.key === "Escape") $("#profCreateRow").hidden = true;
});

/* ---------------- recent ---------------- */
function renderRecent() {
  const sec = $("#secRecent");
  const recent = data.recent;
  if (!recent.length) { sec.hidden = true; return; }
  sec.hidden = false;
  $("#recentCount").textContent = recent.length;
  const box = $("#recentList");
  box.innerHTML = "";
  for (const r of recent) {
    const b = document.createElement("button");
    b.className = "recent-row";
    b.innerHTML = `<span class="ftype">${extOf(r.path)}</span><span>${r.path}</span><span class="rtime">${fmtTime(r.lastOpened)}</span>`;
    b.addEventListener("click", () => act(() => D.openFile(r.path)));
    box.append(b);
  }
}
$("#recentClear").addEventListener("click", () => act(() => D.clearRecent()));

/* ---------------- роли ---------------- */
function renderRoles() {
  const box = $("#roleList");
  box.innerHTML = "";
  for (const r of data.roles) {
    const b = document.createElement("button");
    b.className = "role-row";
    b.innerHTML = `
      <span class="r-key">${r.key}:</span><span class="r-val">${r.value}</span>
      <span class="r-src ${r.isOverride ? "ovr" : ""}">${r.isOverride ? "(override)" : "(config)"}</span>`;
    b.addEventListener("click", () => toast(`Pick colorspace for role: ${r.key}`));
    box.append(b);
  }
}
$("#rolesReset").addEventListener("click", () => act(() => D.resetRoles()));

/* ---------------- config dropdown ---------------- */
function activeConfigName() {
  return data.configs.find((c) => c.active)?.name ?? "";
}

function renderConfig() {
  const active = activeConfigName();
  $("#configName").textContent = active;
  $("#stOcio").textContent = `OCIO: ${active}`;
  const menu = $("#configMenu");
  menu.innerHTML = "";
  for (const c of data.configs) {
    const b = document.createElement("button");
    b.setAttribute("role", "menuitemradio");
    b.setAttribute("aria-checked", String(c.active));
    b.innerHTML = `${c.name}${c.builtin ? '<span class="builtin">built-in</span>' : ""}`;
    b.addEventListener("click", async () => {
      await act(() => D.setConfig(c.name));
      closeConfig();
    });
    menu.append(b);
  }
}
const chip = $("#configChip"), menu = $("#configMenu");
function closeConfig() { menu.hidden = true; chip.setAttribute("aria-expanded", "false"); }
chip.addEventListener("click", (e) => {
  e.stopPropagation();
  const open = menu.hidden;
  menu.hidden = !open;
  chip.setAttribute("aria-expanded", String(open));
  if (open) menu.querySelector("button")?.focus();
});
document.addEventListener("click", (e) => {
  if (!menu.hidden && !menu.contains(e.target) && e.target !== chip) closeConfig();
});

/* ---------------- статус-бар / версия ---------------- */
function renderStatus() {
  const theme = data.settings?.theme ?? "";
  $("#stTheme").textContent = theme ? `Theme: ${theme[0].toUpperCase()}${theme.slice(1)}` : "";
  $("#verChip").textContent = data.settings?.version ? `v${data.settings.version}` : "";
}

/* ---------------- поиск ---------------- */
$("#search").addEventListener("input", (e) => {
  state.query = e.target.value.trim().toLowerCase();
  renderApps();
  renderProjects();
});
document.addEventListener("keydown", (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
    e.preventDefault();
    $("#search").focus();
  }
  if (e.key === "Escape") closeConfig();
});

/* ---------------- шапка окна (вне контракта моста) ---------------- */
// WebView2 игнорирует -webkit-app-region: перетаскивание — через host (DragMove в окне)
$(".titlebar").addEventListener("mousedown", (e) => {
  if (e.target.closest(".tb-btn")) return;
  if (e.button !== 0) return;
  D.windowCmd("dragStart");
});
$("#tbMin").addEventListener("click", () => D.windowCmd("minimize"));
$("#tbClose").addEventListener("click", () => D.windowCmd("close"));
$("#tbLauncher").addEventListener("click", () => D.windowCmd("switch"));
// ресайз-грип: нативный уголок WebView2 перекрывает — тянем через host (HTBOTTOMRIGHT)
$("#resizeGrip").addEventListener("mousedown", (e) => {
  if (e.button !== 0) return;
  D.windowCmd("resizeStart");
});
$("#appAdd").addEventListener("click", () => act(() => D.rescan()));
$("#appRescan").addEventListener("click", () => act(() => D.rescan()));
$("#projAdd").addEventListener("click", () => act(() => D.addProjectRoot()));

/* ---------------- старт и push-события ---------------- */
async function refresh() {
  // ошибка данных не должна убивать рендер молча — говорим в консоль и в тост
  try {
    data = await D.getState();
    D.applyThemeTokens(data.tokens); // палитра приложения при каждом снимке — дёшево
    renderApps();
    renderProjects();
    renderRunning();
    renderProfiles();
    renderRecent();
    renderRoles();
    renderConfig();
    renderStatus();
  } catch (e) {
    console.error("refresh failed:", e);
    toast(`Error: ${e.message ?? e}`);
  }
}

// внешние изменения хоста: пришли данные — перерисовали всё (снимок недорогой)
D.on("runningChanged", refresh);
D.on("stateChanged", refresh);
D.on("themeChanged", (msg) => {
  D.applyThemeTokens(msg?.tokens);
  refresh();
});

refresh();
