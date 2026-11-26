namespace EpgBuilder;

/// <summary>
/// The /guide page: a TV-guide grid of what is in epg.xml.gz. Rows are virtualised and programmes are loaded
/// per visible channel and day from /api/guide/programmes, so it stays fast with 10,000+ channels.
/// </summary>
public static class GuidePage
{
    public const string Html = """
<!doctype html><html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>EPG Guide</title>
<style>
:root{--bg:#f6f7f9;--card:#fff;--fg:#1d2330;--muted:#667085;--line:#e4e7ec;--accent:#3056d3;
  --prog:#eef1f6;--prog-h:#e2e7f0;--live:#dfe8ff;--live-b:#3056d3;--now:#e5484d;--past:.55}
@media (prefers-color-scheme:dark){:root{--bg:#12151b;--card:#1b2028;--fg:#e6e9ef;--muted:#98a2b3;--line:#2c333f;--accent:#7b9bff;
  --prog:#222833;--prog-h:#2a3140;--live:#25335a;--live-b:#7b9bff;--now:#ff6369;--past:.5}}
*{box-sizing:border-box}
html,body{height:100%}
body{margin:0;background:var(--bg);color:var(--fg);font:14px/1.4 system-ui,sans-serif;display:flex;flex-direction:column;overflow:hidden}
a{color:var(--accent)}
header{padding:10px 16px;border-bottom:1px solid var(--line);background:var(--card);display:flex;flex-wrap:wrap;gap:8px 12px;align-items:center}
header h1{font-size:17px;margin:0 8px 0 0}
input,select,button{font:inherit;color:var(--fg);background:var(--bg);border:1px solid var(--line);border-radius:8px;padding:5px 10px}
input[type=search]{width:220px;max-width:100%}
button{cursor:pointer} button:hover{border-color:var(--accent)}
.muted{color:var(--muted)}
#days{display:flex;gap:4px;overflow-x:auto;padding:8px 16px;border-bottom:1px solid var(--line);background:var(--card);scrollbar-width:thin}
#days button{white-space:nowrap;padding:4px 10px}
#days button.on{background:var(--accent);border-color:var(--accent);color:#fff}
#grid{flex:1;overflow:auto;position:relative}
#canvas{position:relative}
#head{position:sticky;top:0;z-index:3;height:30px;background:var(--card);border-bottom:1px solid var(--line)}
#corner{position:sticky;left:0;z-index:4;height:30px;background:var(--card);border-right:1px solid var(--line);display:flex;align-items:center;padding:0 10px;font-weight:600}
.hour{position:absolute;top:0;height:30px;border-left:1px solid var(--line);padding:6px 6px;color:var(--muted);font-variant-numeric:tabular-nums;white-space:nowrap}
#rows{position:relative}
.row{position:absolute;left:0;border-bottom:1px solid var(--line)}
.ch{position:sticky;left:0;z-index:2;height:100%;background:var(--card);border-right:1px solid var(--line);display:flex;gap:8px;align-items:center;padding:0 8px;cursor:pointer}
.ch img{width:40px;height:30px;object-fit:contain;flex:none}
.ch .ph{width:40px;height:30px;flex:none;border-radius:4px;background:var(--prog);display:flex;align-items:center;justify-content:center;font-size:10px;color:var(--muted);text-transform:uppercase}
.ch .t{min-width:0} .ch .n{font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.ch .s{font-size:12px;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.p{position:absolute;top:3px;bottom:3px;background:var(--prog);border-radius:6px;padding:4px 8px;overflow:hidden;cursor:pointer;border:1px solid transparent}
.p:hover{background:var(--prog-h)}
.p.past{opacity:var(--past)}
.p.live{background:var(--live);border-color:var(--live-b)}
.p .pt{font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.p.cu .pt::before{content:"";display:inline-block;width:12px;height:12px;margin:0 4px -1px 0;background:var(--accent);
  -webkit-mask:var(--replay) center/contain no-repeat;mask:var(--replay) center/contain no-repeat}
:root{--replay:url('data:image/svg+xml;utf8,<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><path d="M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z"/></svg>')}
.p .pm{font-size:12px;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.empty{position:absolute;top:0;bottom:0;display:flex;align-items:center;padding-left:12px;color:var(--muted)}
#now{position:absolute;top:0;width:2px;background:var(--now);z-index:1;pointer-events:none}
#panel{position:fixed;top:0;right:0;bottom:0;width:420px;max-width:100%;background:var(--card);border-left:1px solid var(--line);
  box-shadow:-8px 0 24px rgba(0,0,0,.15);z-index:10;padding:16px 18px;overflow:auto;transform:translateX(105%);transition:transform .15s}
#panel.open{transform:none}
#panel h2{margin:0 32px 4px 0;font-size:18px}
#panel .close{position:absolute;top:10px;right:10px}
#panel dl{display:grid;grid-template-columns:auto 1fr;gap:4px 12px;margin:12px 0}
#panel dt{color:var(--muted)} #panel dd{margin:0;word-break:break-word}
#panel .desc{white-space:pre-wrap;margin:12px 0}
#panel .chip{display:inline-block;background:var(--prog);border-radius:999px;padding:1px 8px;margin:2px 4px 2px 0;font-size:12px}
#panel img.pi{max-width:100%;border-radius:8px;margin-top:8px}
#msg{padding:40px 16px;text-align:center}
.pimg{position:relative;margin-top:10px}
.pimg img.pi{display:block;width:100%;margin:0}
.bigplay{position:absolute;inset:0;margin:auto;width:78px;height:78px;border-radius:50%;border:2px solid rgba(255,255,255,.85);
  background:rgba(10,14,22,.55);color:#fff;display:flex;align-items:center;justify-content:center;padding:0;
  backdrop-filter:blur(4px);box-shadow:0 6px 24px rgba(0,0,0,.45);transition:transform .12s,background .12s}
.bigplay:hover{transform:scale(1.08);background:var(--accent);border-color:#fff}
.bigplay svg{width:34px;height:34px;margin-left:5px}
.actions{display:flex;flex-wrap:wrap;gap:8px;margin:14px 0 4px}
.actions button{display:inline-flex;align-items:center;gap:6px;padding:7px 14px;font-weight:600}
.actions svg{width:16px;height:16px}
.actions .primary{background:var(--accent);border-color:var(--accent);color:#fff}
.actions .primary:hover{filter:brightness(1.12)}
.note{font-size:13px;margin:10px 0 0}
#player{position:fixed;inset:0;z-index:20;background:rgba(0,0,0,.78);display:none;align-items:center;justify-content:center;padding:16px}
#player.open{display:flex}
#pbox{width:min(1100px,100%);background:var(--card);border-radius:12px;overflow:hidden;box-shadow:0 20px 60px rgba(0,0,0,.5)}
#ptop{display:flex;gap:8px;align-items:center;padding:10px 12px}
#ptop .tt{flex:1;min-width:0}
#ptitle{font-weight:600;font-size:16px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
#psub{font-size:13px;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
#pstream{max-width:220px}
#pvideo{display:block;width:100%;aspect-ratio:16/9;max-height:calc(100vh - 150px);background:#000}
#pfoot{display:flex;gap:12px;justify-content:space-between;padding:8px 12px;font-size:13px;color:var(--muted)}
#pmsg.err{color:var(--now)}
@media (max-width:600px){#player{padding:0} #pbox{border-radius:0} #pstream{max-width:120px}}
</style></head><body>
<header>
  <h1>EPG Guide</h1>
  <input type="search" id="q" placeholder="Search channel…" autocomplete="off">
  <select id="country"><option value="">All countries</option></select>
  <select id="source"><option value="">All sources</option></select>
  <label class="muted"><input type="checkbox" id="catchup"> catch-up only</label>
  <button id="nowBtn">Now</button>
  <span class="muted" id="count"></span>
  <span class="muted" id="fileinfo" style="margin-left:auto"></span>
  <a href="/">Status</a>
</header>
<div id="days"></div>
<div id="grid"><div id="msg" class="muted">Loading channels…</div></div>
<aside id="panel"><button class="close" id="close">✕</button><div id="pbody"></div></aside>
<div id="player"><div id="pbox">
  <div id="ptop">
    <div class="tt"><div id="ptitle"></div><div id="psub"></div></div>
    <button id="pswitch" hidden></button>
    <select id="pstream" title="Stream"></select>
    <button id="pfull" title="Full screen">⛶</button>
    <button id="pclose" title="Close (Esc)">✕</button>
  </div>
  <video id="pvideo" controls playsinline></video>
  <div id="pfoot"><span id="pmsg"></span><span>Uses 1 provider connection · closing frees it</span></div>
</div></div>
<script>
"use strict";
const ROW_H = 56, PPM = 4, HEAD_H = 30;          // pixels per minute
const CH_W = matchMedia("(max-width:600px)").matches ? 150 : 240;
const DAY = 86400, DAY_W = 24 * 60 * PPM;
const $ = id => document.getElementById(id);
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const hm = t => new Date(t * 1000).toLocaleTimeString([], {hour:"2-digit", minute:"2-digit"});
const dayLabel = t => new Date(t * 1000).toLocaleDateString([], {weekday:"short", day:"numeric", month:"short"});
const nowSec = () => Math.floor(Date.now() / 1000);
const localMidnight = t => { const d = new Date(t * 1000); d.setHours(0,0,0,0); return Math.floor(d / 1000); };
const store = (k, v) => { try { v === undefined ? (v = localStorage.getItem(k)) : localStorage.setItem(k, v); } catch { v = null; } return v; };

let index, all = [], list = [], dayStart = localMidnight(nowSec());
const cache = new Map();      // `${dayStart}|${key}` -> programmes, or "loading"
let canvas, rows, nowLine, renderQueued = false, fetchTimer = 0;

async function init() {
  const r = await fetch("/api/guide/channels");
  if (!r.ok) { $("msg").textContent = "No guide yet: wait for the first build to finish, then reload."; return; }
  index = await r.json();
  if (index.epgBytes) {
    const built = new Date(index.generated).toLocaleString([], {weekday:"short", day:"numeric", month:"short", hour:"2-digit", minute:"2-digit"});
    $("fileinfo").textContent = `epg.xml.gz: ${(index.epgBytes / 1048576).toFixed(1)} MB · ${index.programmes.toLocaleString()} programmes · built ${built}`;
  }
  all = index.channels.map(c => ({...c, search: (c.names.join(" ") + " " + c.id + " " + c.country).toLowerCase(),
    archiveDays: Math.max(0, ...(c.play || []).map(s => s.archiveDays))}));
  fillSelect("country", all.map(c => c.country));
  fillSelect("source", all.map(c => c.source));
  $("country").value = store("guide.country") || "";
  buildDays();
  buildGrid();
  applyFilter();
  scrollToNow();
  for (const id of ["country", "source", "catchup"]) $(id).addEventListener("change", () => { store("guide.country", $("country").value); applyFilter(); });
  let t; $("q").addEventListener("input", () => { clearTimeout(t); t = setTimeout(applyFilter, 150); });
  $("nowBtn").onclick = () => { if (localMidnight(nowSec()) !== dayStart) setDay(localMidnight(nowSec())); scrollToNow(); };
  $("close").onclick = () => $("panel").classList.remove("open");
  document.addEventListener("keydown", e => {
    if (e.key !== "Escape" || document.fullscreenElement) return;
    if ($("player").classList.contains("open")) closePlayer(); else $("panel").classList.remove("open");
  });
  initPlayer();
  setInterval(() => { placeNow(); queueRender(); }, 60000);
}

function fillSelect(id, values) {
  const counts = {}; for (const v of values) counts[v] = (counts[v] || 0) + 1;
  for (const v of Object.keys(counts).sort()) $(id).insertAdjacentHTML("beforeend", `<option value="${esc(v)}">${esc(v)} (${counts[v]})</option>`);
}

function buildDays() {
  const box = $("days"), first = localMidnight(index.from), last = localMidnight(index.to);
  const today = localMidnight(nowSec());
  for (let d = first; d <= last; d = localMidnight(d + DAY + 7200)) {
    const b = document.createElement("button");
    b.textContent = d === today ? "Today" : dayLabel(d);
    b.dataset.day = d;
    b.onclick = () => setDay(d);
    box.append(b);
  }
  markDay();
}
function markDay() {
  for (const b of $("days").children) {
    const on = +b.dataset.day === dayStart;
    b.classList.toggle("on", on);
    if (on) b.scrollIntoView({block:"nearest", inline:"center"});
  }
}
function setDay(d) { dayStart = d; markDay(); drawHead(); placeNow(); render(); }

function buildGrid() {
  const g = $("grid");
  g.innerHTML = `<div id="canvas" style="width:${CH_W + DAY_W}px"><div id="head"></div><div id="rows"><div id="now"></div></div></div>`;
  canvas = $("canvas"); rows = $("rows"); nowLine = $("now");
  g.addEventListener("scroll", queueRender, {passive:true});
  addEventListener("resize", queueRender);
  rows.addEventListener("click", onClick);
  drawHead();
}
function drawHead() {
  let h = `<div id="corner" style="width:${CH_W}px">${esc(dayLabel(dayStart))}</div>`;
  for (let i = 0; i < 24; i++)
    for (const half of [0, 30])
      h += `<div class="hour" style="left:${CH_W + (i * 60 + half) * PPM}px">${hm(dayStart + i * 3600 + half * 60)}</div>`;
  $("head").innerHTML = h;
}

function applyFilter() {
  const q = $("q").value.trim().toLowerCase().split(/\s+/).filter(Boolean);
  const country = $("country").value, source = $("source").value, cu = $("catchup").checked;
  list = all.filter(c => (!country || c.country === country) && (!source || c.source === source) && (!cu || c.catchup)
                      && q.every(w => c.search.includes(w)));
  $("count").textContent = `${list.length.toLocaleString()} of ${all.length.toLocaleString()} channels`;
  rows.style.height = list.length * ROW_H + "px";
  nowLine.style.height = list.length * ROW_H + "px";
  $("grid").scrollTop = 0;
  placeNow();
  render();
}

function placeNow() {
  const n = nowSec();
  nowLine.style.display = n >= dayStart && n < dayStart + DAY ? "" : "none";
  nowLine.style.left = CH_W + (n - dayStart) / 60 * PPM + "px";
}
function scrollToNow() {
  const n = nowSec();
  if (n >= dayStart && n < dayStart + DAY) $("grid").scrollLeft = Math.max(0, (n - dayStart) / 60 * PPM - 60 * PPM);
}

function queueRender() { if (!renderQueued) { renderQueued = true; requestAnimationFrame(() => { renderQueued = false; render(); }); } }

function render() {
  const g = $("grid");
  const first = Math.max(0, Math.floor((g.scrollTop - HEAD_H) / ROW_H) - 5);
  const last = Math.min(list.length, Math.ceil((g.scrollTop + g.clientHeight) / ROW_H) + 5);
  const n = nowSec(), missing = [];
  let html = "";
  for (let i = first; i < last; i++) {
    const c = list[i], progs = cache.get(dayStart + "|" + c.key);
    if (progs === undefined) missing.push(c.key);
    html += `<div class="row" style="top:${i * ROW_H}px;height:${ROW_H}px;width:${CH_W + DAY_W}px">` +
      `<div class="ch" data-i="${i}" style="width:${CH_W}px">` +
      (c.icon ? `<img loading="lazy" src="${esc(c.icon)}" alt="" onerror="this.outerHTML='<div class=ph>${esc(c.country)}</div>'">` : `<div class="ph">${esc(c.country)}</div>`) +
      `<div class="t"><div class="n" title="${esc(c.name)}">${esc(c.name)}</div><div class="s">${esc(c.country)} · ${esc(c.source)}${c.catchup ? " · catch-up" : ""}</div></div></div>`;
    if (Array.isArray(progs)) {
      const shown = progs.filter(p => p.stop > c.from);
      if (shown.length === 0) html += `<div class="empty" style="left:${CH_W}px">No programmes on this day</div>`;
      shown.forEach((p, j) => {
        const s = Math.max(p.start, dayStart), e = Math.min(p.stop, dayStart + DAY);
        if (e <= s) return;
        const left = CH_W + (s - dayStart) / 60 * PPM, w = Math.max(2, (e - s) / 60 * PPM - 2);
        // Catch-up: on now or already aired, and still within the channel's catch-up days.
        const cu = c.archiveDays > 0 && p.start <= n && p.start >= n - c.archiveDays * DAY;
        const cls = (p.stop <= n ? "p past" : p.start <= n ? "p live" : "p") + (cu ? " cu" : "");
        html += `<div class="${cls}" data-i="${i}" data-j="${progs.indexOf(p)}" style="left:${left}px;width:${w}px" title="${esc(hm(p.start) + "–" + hm(p.stop) + "  " + p.title + (cu ? "\n↺ catch-up: play from the start" : ""))}">` +
          (w > 30 ? `<div class="pt">${esc(p.title)}</div><div class="pm">${hm(p.start)}–${hm(p.stop)}${p.subTitle ? " · " + esc(p.subTitle) : ""}</div>` : "") + `</div>`;
      });
    } else {
      html += `<div class="empty" style="left:${CH_W}px">Loading…</div>`;
    }
    html += `</div>`;
  }
  rows.innerHTML = html;
  rows.append(nowLine);
  if (missing.length) { clearTimeout(fetchTimer); fetchTimer = setTimeout(() => load(missing), 120); }
}

async function load(keys) {
  const day = dayStart;
  keys = keys.filter(k => !cache.has(day + "|" + k));
  if (!keys.length) return;
  for (const k of keys) cache.set(day + "|" + k, "loading");
  for (let i = 0; i < keys.length; i += 100) {
    const chunk = keys.slice(i, i + 100);
    const qs = chunk.map(k => "keys=" + encodeURIComponent(k)).join("&") + `&from=${day}&to=${day + DAY}`;
    try {
      const r = await fetch("/api/guide/programmes?" + qs);
      const data = r.ok ? await r.json() : {};
      for (const k of chunk) cache.set(day + "|" + k, data[k] || []);
    } catch { for (const k of chunk) cache.delete(day + "|" + k); }
  }
  if (day === dayStart) queueRender();
}

function onClick(e) {
  const el = e.target.closest(".p,.ch");
  if (!el) return;
  const c = list[+el.dataset.i];
  if (el.classList.contains("ch")) showChannel(c);
  else showProgramme(c, cache.get(dayStart + "|" + c.key)[+el.dataset.j]);
}

const row = (k, v) => v === undefined || v === null || v === "" ? "" : `<dt>${k}</dt><dd>${v}</dd>`;

const PLAY_SVG = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 4.5v15l12.5-7.5z" fill="currentColor"/></svg>`;
const START_SVG = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 5h2.5v14H5zM9 12l10.5-7v14z" fill="currentColor"/></svg>`;
let panelActions = [];   // play actions of the open panel, called by index from the buttons

// Streams that have this programme in their catch-up archive.
const archiveStreams = (c, p) => (c.play || []).filter(s => s.archiveDays > 0 && p.start >= nowSec() - s.archiveDays * DAY);

// What can be played for a programme: live while it's on, from the start while it's on or after it ended (catch-up).
function playActions(c, p) {
  const n = nowSec(), acts = [];
  let note = "";
  if (!c.play || !c.play.length) return {acts, note};
  const archive = archiveStreams(c, p).length > 0;
  if (p.start <= n && p.stop > n) {
    acts.push({label: "Watch live", icon: PLAY_SVG, run: () => openPlayer(c, p, "live")});
    if (archive && n - p.start >= 120) acts.push({label: "Play from the start", icon: START_SVG, run: () => openPlayer(c, p, "start")});
    else if (!archive) note = "No catch-up on this channel, so only live.";
  } else if (p.stop <= n) {
    if (archive) acts.push({label: "Play", icon: PLAY_SVG, run: () => openPlayer(c, p, "start")});
    else note = c.catchup ? "This programme is older than the catch-up period of this channel." : "No catch-up on this channel, so past programmes can't be played.";
  } else {
    note = `Starts ${dayLabel(p.start)} at ${hm(p.start)}.`;
    acts.push({label: "Watch channel live", icon: PLAY_SVG, secondary: true, run: () => openPlayer(c, null, "live")});
  }
  return {acts, note};
}
const actionButtons = acts => acts.length
  ? `<div class="actions">${acts.map((a, i) => `<button class="${a.secondary ? "" : "primary"}" onclick="panelActions[${i}].run()">${a.icon}${esc(a.label)}</button>`).join("")}</div>` : "";

function showProgramme(c, p) {
  const mins = Math.round((p.stop - p.start) / 60);
  const {acts, note} = playActions(c, p);
  panelActions = acts;
  const main = acts.find(a => !a.secondary);
  $("pbody").innerHTML =
    `<h2>${esc(p.title)}</h2>` +
    (p.subTitle ? `<div><b>${esc(p.subTitle)}</b></div>` : "") +
    `<div class="muted">${dayLabel(p.start)} · ${hm(p.start)}–${hm(p.stop)} · ${mins} min</div>` +
    actionButtons(acts) + (note ? `<p class="muted note">${esc(note)}</p>` : "") +
    (p.categories.length ? `<div style="margin-top:8px">${p.categories.map(x => `<span class="chip">${esc(x)}</span>`).join("")}</div>` : "") +
    (p.desc ? `<div class="desc">${esc(p.desc)}</div>` : `<p class="muted">No description.</p>`) +
    (p.icon ? `<div class="pimg"><img class="pi" loading="lazy" src="${esc(p.icon)}" alt="">` +
       (main ? `<button class="bigplay" title="${esc(main.label)}" onclick="panelActions[${acts.indexOf(main)}].run()">${PLAY_SVG}</button>` : "") + `</div>` : "") +
    `<dl>${row("Episode", esc(p.episode))}${row("Channel", esc(c.name))}${row("From source", esc(p.source))}</dl>` +
    `<button onclick='showChannel(list[${list.indexOf(c)}])'>Channel details</button>`;
  $("panel").classList.add("open");
}

function showChannel(c) {
  panelActions = c.play && c.play.length ? [{label: "Watch live", icon: PLAY_SVG, run: () => openPlayer(c, null, "live")}] : [];
  $("pbody").innerHTML =
    `<h2>${esc(c.name)}</h2><div class="muted">${esc(c.country)} · ${c.streams} stream${c.streams === 1 ? "" : "s"}</div>` +
    actionButtons(panelActions) +
    `<dl>` +
      row("XMLTV id", `<code>${esc(c.id)}</code>`) +
      row("Key", `<code>${esc(c.key)}</code>`) +
      row("Matched by", `${esc(c.method)} (score ${c.score})`) +
      row("Source", `${esc(c.source)}: <code>${esc(c.sourceChannel)}</code>`) +
      row("Gap fillers", c.fills.map(f => `<code>${esc(f)}</code>`).join("<br>")) +
      row("Catch-up", c.catchup ? "yes" : "no") +
      row("History from", dayLabel(c.from) + " " + hm(c.from)) +
      row("Names", c.names.map(esc).join("<br>")) +
    `</dl><p class="muted">Wrong match? Put the key in <code>config/overrides.json</code>.</p>`;
  $("panel").classList.add("open");
}

// ---- Player: plays the provider's HLS stream straight in the browser (via /play/<id>.m3u8, which redirects). ----
const HLS_JS = "https://cdn.jsdelivr.net/npm/hls.js@1.5.13/dist/hls.min.js";
const player = {hls: null, c: null, p: null, mode: "live", streams: [], seq: 0};
let hlsLoading = null;
const loadHls = () => hlsLoading ||= new Promise((ok, fail) => {
  const s = document.createElement("script");
  s.src = HLS_JS; s.onload = ok;
  s.onerror = () => { hlsLoading = null; fail(new Error("Could not load the video player (hls.js) from the internet.")); };
  document.head.append(s);
});
const pmsg = (t, err) => { $("pmsg").textContent = t || ""; $("pmsg").classList.toggle("err", !!err); };

function initPlayer() {
  const v = $("pvideo");
  $("pclose").onclick = closePlayer;
  $("player").addEventListener("click", e => { if (e.target.id === "player") closePlayer(); });
  $("pfull").onclick = () => v.requestFullscreen ? v.requestFullscreen().catch(() => {}) : v.webkitEnterFullscreen?.();
  $("pstream").onchange = () => openPlayer(player.c, player.p, player.mode, +$("pstream").value);
  $("pswitch").onclick = () => openPlayer(player.c, player.p, player.mode === "live" ? "start" : "live");
  v.addEventListener("playing", () => {
    pmsg(player.mode === "live" ? "Live" : "Catch-up");
    // Sound but no picture: the video format isn't supported by the browser (e.g. old MPEG-2 streams).
    const seq = player.seq;
    setTimeout(() => {
      if (seq !== player.seq || v.paused || v.videoWidth > 0) return;
      const name = player.stream ? player.stream.name : "This stream";
      if (player.streams.some(x => !player.tried.has(x.id))) tryNextStream(`${name}: this browser can't show its video.`);
      else pmsg(`Sound only: this browser can't show the video of ${name} (an old video format).`, true);
    }, 4000);
  });
  v.addEventListener("waiting", () => pmsg("Buffering…"));
  v.addEventListener("ended", () => {
    // "From the start" of a programme that is still on: the archive ends at the moment it was opened, so go live.
    if (player.mode === "start" && player.p && player.p.stop > nowSec()) {
      openPlayer(player.c, player.p, "live", +$("pstream").value);
      pmsg("Caught up, now live");
    }
  });
}

function stopVideo() {
  if (player.hls) { player.hls.destroy(); player.hls = null; }
  const v = $("pvideo");
  v.pause(); v.removeAttribute("src"); v.load();   // closes the connection to the provider
}

function closePlayer() {
  player.seq++;
  stopVideo();
  if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
  $("player").classList.remove("open");
}

function errorText(d) {
  const code = d.response && d.response.code;
  if (code === 401 || code === 403 || code === 509 || code === 429)
    return `The provider refused the stream (HTTP ${code}). Is TiviMate or another device playing? Your subscription may allow only 1 connection.`;
  if (d.details === "manifestLoadError" || d.details === "manifestLoadTimeOut")
    return `Could not open this stream${code ? ` (HTTP ${code})` : ""}. Try another stream from the list.`;
  if (d.type === "mediaError") return "This browser can't play the video of this stream. Try another stream from the list.";
  return `Playback stopped (${d.details}). Try again or pick another stream.`;
}

// A stream failed or is offline: try the channel's next stream that wasn't tried yet.
function tryNextStream(why) {
  const {c, p, mode, streams, tried} = player;
  const next = streams.find(x => !tried.has(x.id));
  if (!next) { stopVideo(); return pmsg(`${why} No other stream of this channel works right now.`, true); }
  openPlayer(c, p, mode, next.id, tried, why);
}

async function openPlayer(c, p, mode, streamId, tried, why) {
  const seq = ++player.seq;
  const n = nowSec();
  const streams = mode === "start" ? archiveStreams(c, p) : (c.play || []);
  if (!streams.length) return;
  const saved = +store("guide.stream." + c.key);
  const s = streams.find(x => x.id === streamId) || streams.find(x => x.id === saved) || streams[0];
  if (streamId && !tried) store("guide.stream." + c.key, String(s.id));   // remember a stream picked by hand
  tried = tried || new Set();
  tried.add(s.id);
  Object.assign(player, {c, p, mode, streams, tried, stream: s});

  const live = p && p.start <= n && p.stop > n;
  $("ptitle").textContent = p && mode === "start" ? p.title : (live ? p.title : c.name);
  $("psub").textContent = mode === "live"
    ? `${c.name} · live` + (live ? ` · ${hm(p.start)}–${hm(p.stop)}` : "")
    : `${c.name} · ${dayLabel(p.start)} ${hm(p.start)}–${hm(p.stop)} · from the start`;
  const canStart = live && archiveStreams(c, p).length && n - p.start >= 120;
  $("pswitch").hidden = !(mode === "start" ? live : canStart);
  $("pswitch").innerHTML = mode === "start" ? `${PLAY_SVG.replace("<svg", '<svg width="14" height="14"')} Go live` : `${START_SVG.replace("<svg", '<svg width="14" height="14"')} From the start`;
  $("pstream").innerHTML = streams.map(x => `<option value="${x.id}">${esc(x.name)}</option>`).join("");
  $("pstream").value = String(s.id);
  $("pstream").hidden = streams.length < 2;
  $("player").classList.add("open");
  pmsg(why ? `${why} Trying ${s.name}…` : "Loading…");
  stopVideo();

  let url = `/play/${s.id}.m3u8`;
  if (mode === "start") {
    // The current minute isn't in the archive yet, so a programme that is still on is played up to a minute ago.
    const minutes = Math.max(1, Math.ceil((Math.min(p.stop, n - 60) - p.start) / 60));
    url += `?start=${p.start}&minutes=${minutes}`;
  }
  const v = $("pvideo");
  try { await loadHls(); } catch (e) { if (!v.canPlayType("application/vnd.apple.mpegurl")) return pmsg(e.message, true); }
  if (seq !== player.seq) return;   // closed or switched while loading
  if (window.Hls && Hls.isSupported()) {
    const hls = player.hls = new Hls({backBufferLength: 90});
    hls.on(Hls.Events.ERROR, (_, d) => {
      if (!d.fatal || player.hls !== hls) return;
      const code = d.response && d.response.code;
      // Refused by the provider (connection limit): another stream won't help.
      if ([401, 403, 429, 509].includes(code)) { pmsg(errorText(d), true); stopVideo(); return; }
      tryNextStream(`${s.name} doesn't play.`);
    });
    hls.on(Hls.Events.LEVEL_LOADED, (_, d) => {
      if (player.hls !== hls) return;
      // Offline streams get a short placeholder video ("black.ts") instead of a live playlist.
      const frags = d.details.fragments || [];
      const offline = frags.some(f => /\/black\.ts(\?|$)/.test(f.url)) || (mode === "live" && !d.details.live);
      if (offline) tryNextStream(`${s.name} is offline at the provider.`);
    });
    hls.loadSource(url);
    hls.attachMedia(v);
  } else if (v.canPlayType("application/vnd.apple.mpegurl")) {
    v.src = url;   // Safari / iOS play HLS natively
  } else {
    return pmsg("This browser can't play HLS video.", true);
  }
  v.play().catch(() => pmsg("Press play to start."));
}

init();
</script></body></html>
""";
}
