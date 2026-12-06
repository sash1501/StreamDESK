// StreamDESK: glucose widget ("glucose"), the corner badge and the glucose frame light.
// The value comes from Home Assistant (normally its Dexcom integration) through the agent: GET /api/glucose answers
// { configured, error, entity, name, unit, mgdl, trend, at, hours, history: [[ms, mgdl], …] } (StreamDeskGlucose.cs).
// Deliberately quiet: no sound and no vibration. A low or high reading tints the screen edge (red / yellow), an urgent low
// breathes slowly; old data (no reading for 12 minutes) never tints anything, it only says so.
import '../streamdesk-glucose-de.js';
import { api, cfg, curPage, h, nightOn, online, pages, tp, tpv } from '../main.js';
import { W } from '../registry.js';

const STALE_MS = 12 * 60_000;
const POLL_MS = 30_000;
const MMOL = 18.016;
const ARROWS = { up2: '⇈', up: '↑', up1: '↗', flat: '→', down1: '↘', down: '↓', down2: '⇊' };
const TREND_TEXT = {
  up2: 'rising quickly', up: 'rising', up1: 'rising slightly', flat: 'steady',
  down1: 'falling slightly', down: 'falling', down2: 'falling quickly',
};

/** The enabled glucose widgets' options (on their own or in a Smart Stack). */
function widgetOptions() {
  const out = [];
  for (const p of cfg.pages || []) {
    if (p.enabled === false) continue;
    for (const w of p.widgets || []) {
      if (w.type === 'glucose') out.push(w.options || {});
      else if (w.type === 'stack') {
        let kids = w.options?.widgets;
        if (typeof kids === 'string') { try { kids = JSON.parse(kids); } catch (_) { kids = []; } }
        for (const c of Array.isArray(kids) ? kids : []) if (c && c.type === 'glucose' && c.enabled !== false) out.push(c.options || {});
      }
    }
  }
  return out;
}

const num = (v, d) => (Number.isFinite(+v) && +v > 0 ? +v : d);
function limits(o) {
  return { urgent: num(o.urgentLow, 55), low: num(o.low, 70), high: num(o.high, 180) };
}

// ---------------------------------------------------------------- demo data (option "demo"): clearly marked, never tints
function demo(hours) {
  const now = Date.now(), pts = [];
  for (let t = now - hours * 3600_000; t <= now; t += 5 * 60_000) {
    const x = (t / 3600_000) % 24;
    pts.push([t, Math.round(125 + 55 * Math.sin(x * 1.3) + 18 * Math.sin(x * 4.1))]);
  }
  const last = pts[pts.length - 1][1], prev = pts[pts.length - 2][1];
  const d = last - prev;
  return { configured: true, demo: true, name: tp('Example'), unit: 'mg/dL', mgdl: last, at: now - 90_000, hours,
    trend: d > 8 ? 'up' : d > 3 ? 'up1' : d < -8 ? 'down' : d < -3 ? 'down1' : 'flat', history: pts };
}

// ---------------------------------------------------------------- one shared reading for every widget, badge and frame
let G = null, loadedAt = 0, loading = null;
async function load(force = false) {
  if (loading) return loading;
  if (!force && Date.now() - loadedAt < POLL_MS - 500) return G;
  loading = (async () => {
    try { G = await api('/glucose', 'GET', 8000); } catch (_) { /* keep the last reading; staleness shows */ }
    loadedAt = Date.now();
    loading = null;
    return G;
  })();
  return loading;
}

/** The view of a reading for widget options: value text, state, arrow, age… */
function view(r, o) {
  const lim = limits(o);
  if (!r || !r.configured || r.mgdl == null) return null;
  const mmol = /mmol/i.test(r.unit || '');
  const fmt = (v) => (mmol ? (v / MMOL).toFixed(1).replace('.', ',') : String(Math.round(v)));
  const age = Date.now() - (r.at || 0);
  const stale = !r.at || age > STALE_MS;
  const v = r.mgdl;
  const state = v < lim.urgent ? 'urgent' : v < lim.low ? 'low' : v > lim.high ? 'high' : 'ok';
  // change over about five minutes, from the curve
  let delta = null;
  const hist = r.history || [];
  if (hist.length > 1) {
    const last = hist[hist.length - 1];
    for (let i = hist.length - 2; i >= 0; i--) {
      const dt = last[0] - hist[i][0];
      if (dt >= 4 * 60_000) { if (dt <= 16 * 60_000) delta = Math.round((last[1] - hist[i][1]) * (5 * 60_000) / dt); break; }
    }
  }
  const inRange = hist.length ? Math.round(100 * hist.filter((p) => p[1] >= lim.low && p[1] <= lim.high).length / hist.length) : null;
  return { v, text: fmt(v), unit: mmol ? 'mmol/L' : 'mg/dL', mmol, fmt, state, stale, age, arrow: ARROWS[r.trend] || '', trend: r.trend,
    delta: delta == null ? null : (mmol ? (delta >= 0 ? '+' : '−') + (Math.abs(delta) / MMOL).toFixed(1).replace('.', ',') : (delta >= 0 ? '+' : '−') + Math.abs(delta)),
    inRange, lim, demo: !!r.demo };
}

const ageText = (ms) => (ms < 90_000 ? tp('just now') : tpv('{m} min ago', { m: Math.round(ms / 60_000) }));

// ---------------------------------------------------------------- the curve (SVG, scales with the box)
const SVGNS = 'http://www.w3.org/2000/svg';
function svg(tag, attrs) { const e = document.createElementNS(SVGNS, tag); for (const k in attrs) e.setAttribute(k, attrs[k]); return e; }

function curve(el, r, vw) {
  const W0 = el.clientWidth, H0 = el.clientHeight;
  if (W0 < 40 || H0 < 30) { el.replaceChildren(); return; }
  const hist = r.history || [];
  const now = Date.now(), from = now - (r.hours || 3) * 3600_000;
  const lo = 40, hi = Math.max(260, ...hist.map((p) => p[1] + 15));
  const x = (t) => ((t - from) / (now - from)) * W0;
  const y = (v) => H0 - ((Math.min(Math.max(v, lo), hi) - lo) / (hi - lo)) * H0;
  const s = svg('svg', { viewBox: `0 0 ${W0} ${H0}`, width: W0, height: H0, class: 'gl-svg' });
  s.append(svg('rect', { x: 0, y: y(vw.lim.high), width: W0, height: Math.max(0, y(vw.lim.low) - y(vw.lim.high)), class: 'gl-band' }));
  s.append(svg('line', { x1: 0, x2: W0, y1: y(vw.lim.low), y2: y(vw.lim.low), class: 'gl-lowline' }));
  s.append(svg('line', { x1: 0, x2: W0, y1: y(vw.lim.high), y2: y(vw.lim.high), class: 'gl-highline' }));
  // hour ticks
  for (let t = Math.ceil(from / 3600_000) * 3600_000; t < now; t += 3600_000) {
    s.append(svg('line', { x1: x(t), x2: x(t), y1: H0 - 4, y2: H0, class: 'gl-tick' }));
  }
  const pts = hist.filter((p) => p[0] >= from);
  if (pts.length > 1) {
    // a gap of over 20 minutes breaks the line, so missing data is not drawn as a straight guess
    let d = '';
    pts.forEach((p, i) => { d += (i === 0 || p[0] - pts[i - 1][0] > 20 * 60_000 ? 'M' : 'L') + x(p[0]).toFixed(1) + ' ' + y(p[1]).toFixed(1) + ' '; });
    s.append(svg('path', { d, class: 'gl-line' }));
  }
  if (pts.length) {
    const p = pts[pts.length - 1];
    s.append(svg('circle', { cx: x(p[0]), cy: y(p[1]), r: 4, class: 'gl-dot gl-' + (vw.stale ? 'stale' : vw.state) }));
  }
  el.replaceChildren(s);
}

// ---------------------------------------------------------------- the widget
W.glucose = {
  needs: ['tick'],
  create(box, { o }) {
    const hours = Math.min(24, Math.max(1, num(o.hours, 3)));
    const name = h('span', 'gl-name', String(o.label || '').trim() || tp('Glucose'));
    const value = h('b', 'gl-value');
    const unit = h('span', 'gl-unit');
    const arrow = h('span', 'gl-arrow');
    const sub = h('span', 'gl-sub');
    const extra = h('span', 'gl-extra');
    const chart = h('div', 'gl-chart');
    const msg = h('div', 'gl-msg');
    const head = h('div', 'gl-now', name, h('span', 'gl-big', value, arrow), h('span', 'gl-meta', unit, sub), extra);
    box.append(head, chart, msg);
    let sig = '';
    const render = () => {
      const r = o.demo === true ? demo(hours) : G;
      const vw = view(r, o);
      box.classList.toggle('gl-demo', !!vw?.demo);
      box.dataset.demoLabel = tp('EXAMPLE');
      if (!vw) {
        box.dataset.state = 'none';
        value.textContent = '–'; arrow.textContent = ''; unit.textContent = ''; extra.textContent = '';
        sub.textContent = '';
        const text = !r ? tp('Loading…') : r.error ? tp(r.error) : tp('No reading yet');
        msg.textContent = text;
        msg.hidden = false;
        chart.replaceChildren();
        sig = '';
        return;
      }
      msg.hidden = true;
      box.dataset.state = vw.stale ? 'stale' : vw.state;
      value.textContent = vw.text;
      arrow.textContent = vw.stale ? '' : vw.arrow;
      arrow.title = vw.trend ? tp(TREND_TEXT[vw.trend]) : '';
      unit.textContent = vw.unit;
      sub.textContent = vw.stale ? tpv('no new reading for {m} min', { m: Math.round(vw.age / 60_000) }) : ageText(vw.age);
      extra.textContent = [vw.delta && !vw.stale ? tpv('{d} in 5 min', { d: vw.delta }) : '', vw.inRange != null ? tpv('{p} % in range', { p: vw.inRange }) : '']
        .filter(Boolean).join(' · ');
      const key = JSON.stringify([r.history?.length, r.at, vw.state, vw.stale, chart.clientWidth, chart.clientHeight, Math.floor(Date.now() / 60_000)]);
      if (key !== sig) { sig = key; curve(chart, r, vw); }
    };
    return { update: () => { load().then(render); render(); } };
  },
};

// ---------------------------------------------------------------- corner badge and frame light (whole panel)
let badge = null, frame = null, pulse = 0;
const reduced = () => !!(window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches);

function currentPageHasGlucose() {
  const p = pages[curPage];
  return !!p && (p.widgets || []).some((w) => w.type === 'glucose');
}

function watch() {
  const opts = widgetOptions();
  const live = opts.filter((o) => o.demo !== true);
  const wantFrame = live.some((o) => o.frame !== false);
  const wantBadge = live.some((o) => o.badge !== false);
  if (!live.length) { document.body.classList.remove('gl-low', 'gl-high', 'gl-urgent', 'gl-pulse'); if (badge) badge.hidden = true; return; }
  load();
  const o = live[0];
  const vw = online === false ? null : view(G, o);
  const tint = wantFrame && vw && !vw.stale && !nightOn ? vw.state : 'ok';
  document.body.classList.toggle('gl-low', tint === 'low');
  document.body.classList.toggle('gl-urgent', tint === 'urgent');
  document.body.classList.toggle('gl-high', tint === 'high');
  if (tint !== 'ok' && !frame) { frame = h('div', null); frame.id = 'gl-frame'; frame.setAttribute('aria-hidden', 'true'); document.body.append(frame); }
  // only an urgent low breathes, slowly (a class flip and a CSS transition, no endless animation)
  const breathe = tint === 'urgent' && !document.hidden && !reduced();
  if (breathe && ++pulse % 3 === 0) document.body.classList.toggle('gl-pulse');
  else if (!breathe) document.body.classList.remove('gl-pulse');

  const showBadge = wantBadge && vw && !currentPageHasGlucose();
  if (showBadge && !badge) { badge = h('div', 'gl-badge'); badge.setAttribute('aria-live', 'off'); document.body.append(badge); }
  if (badge) {
    badge.hidden = !showBadge;
    if (showBadge) {
      const text = vw.text + (!vw.stale && vw.arrow ? ' ' + vw.arrow : '');
      if (badge.textContent !== text) badge.textContent = text;
      badge.dataset.state = vw.stale ? 'stale' : vw.state;
      badge.title = `${String(o.label || '').trim() || tp('Glucose')}: ${vw.text} ${vw.unit}, ${vw.stale ? tpv('no new reading for {m} min', { m: Math.round(vw.age / 60_000) }) : ageText(vw.age)}`;
    }
  }
}
// main.js is still loading while this module runs (import cycle): start once it has
setTimeout(() => setInterval(watch, 1000), 0);
