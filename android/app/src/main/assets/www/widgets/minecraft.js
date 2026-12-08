// StreamDESK: a Minecraft server on the panel ("minecraft"). The agent asks the server (StreamDeskMinecraft.cs) and
// answers GET /api/minecraft with { configured, error, online, motd, version, players, max, latencyMs,
// list: [{ name, since, today, dim, x, z, health }], today: [{ name, minutes }], rcon: { tps, mspt, daytime },
// history: [[ms, players]], events: [{ id, name, kind: "join"|"leave", at }] }.
// Quiet like the glucose widget: a join shows a short toast (no sound, no vibration); late in the evening a small
// corner badge says who is still playing, on every page without the widget.
import '../streamdesk-minecraft-de.js';
import { api, cfg, curPage, h, pages, toast, tp } from '../main.js';
import { W } from '../registry.js';

const POLL_MS = 20_000;
const DIM = { overworld: 'Oberwelt', nether: 'Nether', end: 'End' };
const SEEN_KEY = 'sd.mc.seenEvent';
const MC_TYPES = new Set(['minecraft', 'minecraft-mini']);

let M = null, loadedAt = 0, loading = null;
async function load() {
  if (loading) return loading;
  if (Date.now() - loadedAt < POLL_MS - 500) return M;
  loading = (async () => {
    try { M = await api('/minecraft', 'GET', 10000); } catch (_) { /* keep the last answer */ }
    loadedAt = Date.now();
    loading = null;
    return M;
  })();
  return loading;
}

/** The enabled minecraft widgets' options (on their own or in a Smart Stack). */
function widgetOptions() {
  const out = [];
  for (const p of cfg.pages || []) {
    if (p.enabled === false) continue;
    for (const w of p.widgets || []) {
      if (MC_TYPES.has(w.type)) out.push(w.options || {});
      else if (w.type === 'stack') {
        let kids = w.options?.widgets;
        if (typeof kids === 'string') { try { kids = JSON.parse(kids); } catch (_) { kids = []; } }
        for (const c of Array.isArray(kids) ? kids : []) if (c && MC_TYPES.has(c.type) && c.enabled !== false) out.push(c.options || {});
      }
    }
  }
  return out;
}

const hhmm = (ms) => { const d = new Date(ms); return `${d.getHours()}:${String(d.getMinutes()).padStart(2, '0')}`; };
const dur = (m) => {
  m = Math.max(0, Math.round(m));
  if (m < 60) return `${m} Min.`;
  const hh = Math.floor(m / 60), mm = m % 60;
  return mm ? `${hh} Std. ${mm} Min.` : `${hh} Std.`;
};
function phase(t) {
  if (t == null) return null;
  if (t < 12000) return { icon: '☀️', text: 'Tag' };
  if (t < 13800) return { icon: '🌇', text: 'Abend' };
  if (t < 22200) return { icon: '🌙', text: 'Nacht' };
  return { icon: '🌅', text: 'Morgen' };
}
const tpsClass = (v) => (v == null ? '' : v >= 19 ? 'ok' : v >= 15 ? 'warn' : 'bad');
function hue(name) { let x = 0; for (const c of name) x = (x * 31 + c.charCodeAt(0)) % 360; return x; }

function face(name, heads) {
  if (heads) {
    const img = h('img', 'mc-face');
    img.alt = ''; img.loading = 'lazy'; img.referrerPolicy = 'no-referrer';
    img.src = `https://mc-heads.net/avatar/${encodeURIComponent(name)}/64`;
    return img;
  }
  const f = h('span', 'mc-face mc-initial', (name[0] || '?').toUpperCase());
  f.style.setProperty('--mc-h', hue(name));
  return f;
}

/** The player count over the last hours as a step line. */
function curve(svg, labels, hist, hours, max) {
  const now = Date.now(), from = now - hours * 3600_000;
  const pts = (hist || []).filter((p, i, a) => p[0] >= from || (a[i + 1] && a[i + 1][0] >= from));
  const W0 = 300, H0 = 60, top = Math.max(1, max || 0, ...pts.map((p) => p[1]));
  const x = (t) => ((Math.max(t, from) - from) / (now - from)) * W0;
  const y = (v) => H0 - (v / top) * (H0 - 4);
  let d = '';
  pts.forEach((p, i) => { d += i ? `H${x(p[0]).toFixed(1)}V${y(p[1]).toFixed(1)}` : `M${x(p[0]).toFixed(1)},${y(p[1]).toFixed(1)}`; });
  if (pts.length) d += `H${W0}`;
  // the hour labels are HTML on top: text inside the stretched SVG would be distorted
  const ticks = [], marks = [];
  const step = hours > 12 ? 6 : hours > 6 ? 3 : 1;
  for (let t = Math.ceil(from / 3600_000) * 3600_000; t < now; t += 3600_000) {
    const hr = new Date(t).getHours();
    if (hr % step) continue;
    ticks.push(`<line class="mc-tick" x1="${x(t).toFixed(1)}" x2="${x(t).toFixed(1)}" y1="0" y2="${H0}"/>`);
    const m = h('span', null, `${hr} Uhr`);
    m.style.left = `${((x(t) / W0) * 100).toFixed(2)}%`;
    marks.push(m);
  }
  labels.replaceChildren(...marks);
  svg.setAttribute('viewBox', `0 0 ${W0} ${H0}`);
  svg.setAttribute('preserveAspectRatio', 'none');
  svg.innerHTML = ticks.join('') + (d ? `<path class="mc-area" d="${d}V${H0}H0Z"/><path class="mc-line" d="${d}"/>` : '');
}

W.minecraft = {
  needs: ['tick'],
  create(box, { o }) {
    const title = h('span', 'mc-title');
    const state = h('span', 'mc-state');
    const big = h('div', 'mc-big');
    const world = h('div', 'mc-world');
    const list = h('div', 'mc-list');
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class', 'mc-curve');
    const labels = h('div', 'mc-hours');
    const chart = h('div', 'mc-chart', svg, labels);
    const msg = h('div', 'mc-msg');
    box.append(h('div', 'mc-head', title, state), h('div', 'mc-top', big, world), list, chart, msg);
    let sig = '';
    const render = () => {
      const r = M;
      const problem = !r ? tp('Loading…') : !r.configured ? tp(r.error || 'No data yet') : null;
      msg.hidden = !problem; msg.textContent = problem || '';
      for (const e of [big, world, list, chart]) e.hidden = !!problem;
      title.textContent = String(o.title || '').trim() || (r?.motd || 'Minecraft');
      if (problem) { state.textContent = ''; sig = ''; return; }
      const key = JSON.stringify([r.at, r.online, r.list, r.today, r.rcon, r.error, r.history?.length, Math.floor(Date.now() / 60_000)]);
      if (key === sig) return;
      sig = key;
      box.dataset.state = r.online ? (r.players > 0 ? 'play' : 'on') : 'off';
      state.replaceChildren(h('i', 'mc-dot'), r.online ? `online${r.latencyMs != null ? ` · ${r.latencyMs} ms` : ''}` : tp(r.error || 'offline'));
      big.replaceChildren(h('b', null, String(r.online ? r.players : 0)), h('span', null, ` / ${r.max || '–'}`), h('small', null, 'Spieler online'));
      // the world: time of day, server load
      const w = [];
      const ph = phase(r.rcon?.daytime);
      if (ph) w.push(h('span', 'mc-pill', `${ph.icon} ${ph.text}`));
      if (r.rcon?.tps != null) w.push(h('span', `mc-pill mc-${tpsClass(r.rcon.tps)}`, `TPS ${r.rcon.tps.toFixed(1)}`));
      if (r.rcon?.mspt != null) w.push(h('span', 'mc-pill', `${Math.round(r.rcon.mspt)} ms/Tick`));
      if (!w.length && r.version) w.push(h('span', 'mc-pill', r.version));
      world.replaceChildren(...w);
      // who is playing, or who played today
      const people = r.online ? r.list || [] : [];
      if (people.length) {
        list.replaceChildren(...people.map((p) => h('div', 'mc-row',
          face(p.name, o.heads === true),
          h('span', 'mc-name', p.name),
          h('span', 'mc-where', [p.dim ? DIM[p.dim] || p.dim : '', p.since ? `seit ${hhmm(p.since)}` : '', p.today >= 1 ? `heute ${dur(p.today)}` : '']
            .filter(Boolean).join(' · ')))));
      } else {
        const lastLeave = [...(r.events || [])].reverse().find((e) => e.kind === 'leave');
        const played = (r.today || []).slice(0, 4).map((x) => `${x.name} ${dur(x.minutes)}`).join(', ');
        list.replaceChildren(
          h('div', 'mc-empty', r.online ? 'Niemand online' : 'Server nicht erreichbar'),
          lastLeave ? h('div', 'mc-note', `Zuletzt: ${lastLeave.name} bis ${hhmm(lastLeave.at)}`) : '',
          played ? h('div', 'mc-note', `Heute gespielt: ${played}`) : '');
      }
      chart.hidden = o.curve === false || !(r.history || []).length;
      if (!chart.hidden) curve(svg, labels, r.history, Math.min(24, Math.max(1, +o.hours || 12)), r.max);
    };
    return { update: () => { load().then(render); render(); } };
  },
};

// ---------------------------------------------------------------- the small tile: status, count and names
W['minecraft-mini'] = {
  needs: ['tick'],
  create(box, { o }) {
    const title = h('span', 'mcm-title');
    const dot = h('i', 'mc-dot');
    const big = h('div', 'mcm-big');
    const who = h('div', 'mcm-who');
    const msg = h('div', 'mc-msg');
    box.append(h('div', 'mcm-head', dot, title), big, who, msg);
    let sig = '';
    const render = () => {
      const r = M;
      const problem = !r ? tp('Loading…') : !r.configured ? tp(r.error || 'No data yet') : null;
      msg.hidden = !problem; msg.textContent = problem || '';
      big.hidden = who.hidden = !!problem;
      title.textContent = String(o.title || '').trim() || 'Minecraft';
      if (problem) { sig = ''; return; }
      const key = JSON.stringify([r.online, r.players, r.max, r.list?.map((p) => p.name), r.rcon?.daytime != null && phase(r.rcon.daytime)?.icon, r.error, Math.floor(Date.now() / 60_000)]);
      if (key === sig) return;
      sig = key;
      box.dataset.state = r.online ? (r.players > 0 ? 'play' : 'on') : 'off';
      const ph = phase(r.rcon?.daytime);
      big.replaceChildren(h('b', null, String(r.online ? r.players : 0)), h('span', null, `/${r.max || '–'}`), ph ? h('em', null, ph.icon) : '');
      const names = r.online ? (r.list || []).map((p) => p.name) : [];
      if (names.length) who.textContent = names.join(' · ');
      else if (!r.online) who.textContent = tp(r.error || 'offline');
      else {
        const last = [...(r.events || [])].reverse().find((e) => e.kind === 'leave');
        who.textContent = last ? `zuletzt ${last.name}, ${hhmm(last.at)}` : 'niemand online';
      }
      who.classList.toggle('mcm-quiet', !names.length);
    };
    return { update: () => { load().then(render); render(); } };
  },
};

// ---------------------------------------------------------------- joins (toast) and the late-evening badge (whole panel)
let seen = +(localStorage.getItem(SEEN_KEY) || 0), primed = false, badge = null;

function currentPageHasWidget() {
  const p = pages[curPage];
  return !!p && (p.widgets || []).some((w) => MC_TYPES.has(w.type));
}

function watch() {
  const opts = widgetOptions();
  if (!opts.length) { if (badge) badge.hidden = true; return; }
  load();
  const r = M;
  if (!r || !r.configured) return;
  // joins since the last look: the first answer after a start only sets the mark (no burst of old news)
  const events = r.events || [];
  const top = events.length ? events[events.length - 1].id : 0;
  if (top < seen) seen = 0; // the agent restarted and counts from 1 again
  if (primed && opts.some((o) => o.notify !== false)) {
    for (const e of events) if (e.id > seen && e.kind === 'join') toast(`${e.name} ist jetzt online`, '', '⛏ Minecraft', 5);
  }
  if (top !== seen) { seen = top; localStorage.setItem(SEEN_KEY, String(seen)); }
  primed = true;

  const late = Math.max(0, ...opts.map((o) => +o.lateHour || 0));
  const hr = new Date().getHours();
  const names = r.online ? (r.list || []).map((p) => p.name) : [];
  const show = late > 0 && (hr >= late || hr < 5) && names.length > 0 && !currentPageHasWidget();
  if (show && !badge) { badge = h('div', 'mc-badge'); badge.setAttribute('aria-live', 'off'); document.body.append(badge); }
  if (badge) {
    badge.hidden = !show;
    if (show) {
      const text = `⛏ ${names.slice(0, 2).join(', ')}${names.length > 2 ? ` +${names.length - 2}` : ''}`;
      if (badge.textContent !== text) badge.textContent = text;
    }
  }
}
// main.js is still loading while this module runs (import cycle): start once it has
setTimeout(() => setInterval(watch, 5000), 0);
