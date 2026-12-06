// StreamDESK: questions and cards from Claude (streamdesk MCP server, see mcp/ and agent StreamDeskAsk.cs)
//
// "Claude fragt": a question with 2-6 answers to tap. It comes as a live event (streamdesk-ask) and from a list request
// every few seconds (the stream does not replay what it missed while reconnecting). Several questions queue up; an
// answer goes back as POST /api/streamdesk/ask/{id}/answer?index=n (the app's proxy forwards no request body).
// "Claude zeigt": a card with a title, a few lines and key/value pairs. A new one pops up until tapped; the widget
// "claude-cards" keeps the latest ones (and the open questions) on a page.
//
// This module is imported by main.js before main.js itself has run: nothing from it may be used while this file loads,
// only later (from the timers and event handlers below).
import { W } from './registry.js';
import { PREVIEW, agentClock, api, buzz, emit, h, haptic, idle, nightOn, online, rich, setNight, toast, tp, tpv, undim } from './main.js';

// ---------------------------------------------------------------- German texts (the panel's i18n is English-keyed)
(() => {
  const I = window.PhoneBoxI18n;
  if (!I || !I.PANEL) return;
  I.PANEL.de = Object.assign(I.PANEL.de || {}, {
    'Claude asks': 'Claude fragt',
    'Claude shows': 'Claude zeigt',
    'Later': 'Später',
    'Answer': 'Antworten',
    'Answer sent': 'Antwort gesendet',
    '{time} left': 'noch {time}',
    'Time is up': 'Zeit abgelaufen',
    '1 more question': 'noch 1 weitere Frage',
    '{n} more questions': 'noch {n} weitere Fragen',
    'The answer did not reach the computer': 'Die Antwort ist nicht beim Computer angekommen',
    'This question is no longer open': 'Diese Frage ist nicht mehr offen',
    'Tap to close': 'Tippen zum Schließen',
    '{i} of {n}': '{i} von {n}',
    'Open question': 'Offene Frage',
    'Open questions': 'Offene Fragen',
    'No cards from Claude yet': 'Noch keine Karten von Claude',
    'Ask Claude in Claude Code to show you something on the Fold.': 'Bitte Claude in Claude Code, dir etwas auf dem Fold zu zeigen.',
  });
})();

const $ = (id) => document.getElementById(id);

// The agent's clock: expiresAt is the agent's time, so the countdown corrects for a phone clock that is off.
let offset = 0;
const agentNow = () => Date.now() + offset;
const takeOffset = (now, sentAt) => { if (typeof now === 'number') offset = now - (sentAt + Date.now()) / 2; };

const mmss = (ms) => { const s = Math.max(0, Math.ceil(ms / 1000)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };

// ---------------------------------------------------------------- simple text: lines, bullets, **bold**, `code`
function inline(text) {
  const frag = document.createDocumentFragment();
  for (const part of String(text).split(/(\*\*[^*]+\*\*|`[^`]+`)/)) {
    if (!part) continue;
    if (part.startsWith('**') && part.endsWith('**') && part.length > 4) frag.append(h('b', null, rich(part.slice(2, -2))));
    else if (part.startsWith('`') && part.endsWith('`') && part.length > 2) frag.append(h('code', null, part.slice(1, -1)));
    else frag.append(rich(part));
  }
  return frag;
}

/** The card's body: one block per line; "- ", "* " or "• " make a bullet, "# " a heading, an empty line a gap. */
export function bodyEl(text, cls = 'sd-body') {
  const box = h('div', cls);
  let list = null;
  for (const raw of String(text || '').split('\n')) {
    const line = raw.trimEnd();
    const bullet = /^\s*(?:[-*•]|\d+[.)])\s+/.exec(line);
    if (bullet) {
      if (!list) { list = h('ul', 'sd-list'); box.append(list); }
      const numbered = /\d/.test(bullet[0]);
      list.append(h('li', numbered ? 'num' : null, numbered ? bullet[0].trim() + ' ' : '', inline(line.slice(bullet[0].length))));
      continue;
    }
    list = null;
    if (!line.trim()) { box.append(h('div', 'sd-gap')); continue; }
    const head = /^#{1,3}\s+/.exec(line);
    box.append(head ? h('div', 'sd-h', inline(line.slice(head[0].length))) : h('div', 'sd-p', inline(line)));
  }
  return box;
}

function itemsEl(items) {
  if (!Array.isArray(items) || !items.length) return null;
  return h('div', 'sd-items', items.map((it) => h('div', 'sd-item', it.label ? h('span', 'sd-k', rich(it.label)) : null, h('span', 'sd-v', rich(it.value ?? '')))));
}

// ================================================================= questions ("Claude fragt")
let queue = [];               // open questions, oldest first
const hiddenIds = new Set();  // put aside with "Later": still open and in the widget, just not on top of the panel
const finished = new Set();   // answered here or reported done: a list request in flight must not bring them back
let shown = null;             // id on screen
let sending = false;
let overlay = null;

function buildAskOverlay() {
  if (overlay) return overlay;
  overlay = h('div', null);
  overlay.id = 'sdAsk';
  overlay.hidden = true;
  overlay.setAttribute('role', 'dialog');
  overlay.innerHTML = `<div class="sda-card">
    <div class="sda-head"><span class="sda-logo" aria-hidden="true">✳</span><b class="sda-label"></b><span class="sda-ctx"></span>
      <span class="sda-count"></span><span class="sda-time"></span><button type="button" class="sda-later"></button></div>
    <div class="sda-q"></div>
    <div class="sda-detail"></div>
    <div class="sda-opts"></div>
  </div>`;
  overlay.querySelector('.sda-later').addEventListener('click', () => {
    haptic();
    if (shown) hiddenIds.add(shown);
    render();
  });
  document.body.append(overlay);
  return overlay;
}

const visibleQueue = () => queue.filter((q) => !hiddenIds.has(q.id) && !finished.has(q.id));

function setQueue(items) {
  const now = agentNow();
  const before = new Set(queue.map((q) => q.id));
  queue = items.filter((q) => q && q.status === 'pending' && !finished.has(q.id) && q.expiresAt > now)
    .sort((a, b) => a.createdAt - b.createdAt);
  for (const id of hiddenIds) if (!queue.some((q) => q.id === id)) hiddenIds.delete(id);
  if (queue.some((q) => !before.has(q.id))) ring();
  render();
  emit('streamdesk');
}

function ring() {
  undim();
  if (nightOn) setNight(false);
  buzz('0,120,80,120,80,240');
}

function render() {
  const box = buildAskOverlay();
  const vis = PREVIEW ? [] : visibleQueue();
  const q = vis[0];
  document.body.classList.toggle('sd-asking', !!q);
  if (!q) { box.hidden = true; shown = null; return; }
  if (shown !== q.id) {
    shown = q.id;
    sending = false;
    box.querySelector('.sda-label').textContent = tp('Claude asks');
    box.querySelector('.sda-later').textContent = tp('Later');
    box.querySelector('.sda-ctx').textContent = [q.project, q.session].filter(Boolean).join(' · ');
    box.querySelector('.sda-q').replaceChildren(rich(q.question));
    const detail = box.querySelector('.sda-detail');
    detail.replaceChildren(q.detail ? bodyEl(q.detail, 'sd-body') : '');
    detail.hidden = !q.detail;
    const opts = box.querySelector('.sda-opts');
    const n = q.options.length;
    opts.dataset.n = String(n);
    opts.replaceChildren(...q.options.map((o, i) => {
      const b = h('button', 'sda-opt', rich(o));
      b.type = 'button';
      b.addEventListener('click', () => answer(q, i));
      return b;
    }));
    box.hidden = false;
  }
  const more = vis.length - 1;
  box.querySelector('.sda-count').textContent = more > 0 ? (more === 1 ? tp('1 more question') : tpv('{n} more questions', { n: more })) : '';
  tick();
}

function tick() {
  if (!overlay || overlay.hidden || !shown) return;
  const q = queue.find((x) => x.id === shown);
  if (!q) return;
  const left = q.expiresAt - agentNow();
  const time = overlay.querySelector('.sda-time');
  time.textContent = left > 0 ? tpv('{time} left', { time: mmss(left) }) : tp('Time is up');
  time.classList.toggle('low', left < 20_000);
  if (left <= 0) {
    overlay.querySelectorAll('.sda-opt').forEach((b) => { b.disabled = true; });
    const id = q.id;
    setTimeout(() => { if (queue.some((x) => x.id === id && x.expiresAt <= agentNow())) drop(id); }, 1500);
  }
}

function drop(id) {
  finished.add(id);
  if (finished.size > 200) finished.delete(finished.values().next().value);
  queue = queue.filter((q) => q.id !== id);
  hiddenIds.delete(id);
  render();
  emit('streamdesk');
}

async function answer(q, index) {
  if (sending || shown !== q.id) return;
  sending = true;
  haptic();
  const buttons = [...overlay.querySelectorAll('.sda-opt')];
  buttons.forEach((b, i) => { b.disabled = true; b.classList.toggle('picked', i === index); });
  try {
    await api(`/streamdesk/ask/${encodeURIComponent(q.id)}/answer?index=${index}`, 'POST', 5000);
    toast(q.options[index], 'ok', tp('Answer sent'));
    drop(q.id);
  } catch (e) {
    if (e && (e.status === 404 || e.status === 409)) { toast(tp('This question is no longer open'), 'warn'); drop(q.id); return; }
    toast(tp('The answer did not reach the computer'), 'err');
    sending = false;
    if (shown === q.id) buttons.forEach((b) => { b.disabled = false; b.classList.remove('picked'); });
  }
}

/** Brings a question put aside with "Later" back on top (from the widget). */
export function reopenQuestion(id) {
  hiddenIds.delete(id);
  const i = queue.findIndex((q) => q.id === id);
  if (i > 0) queue.unshift(...queue.splice(i, 1));
  shown = null;
  render();
}

let listBusy = false;
async function loadQuestions() {
  if (PREVIEW || listBusy) return;
  listBusy = true;
  try {
    const sentAt = Date.now();
    const res = await api('/streamdesk/ask', 'GET', 8000);
    takeOffset(res.now, sentAt);
    setQueue(Array.isArray(res.items) ? res.items : []);
  } catch (_) { /* an older agent without these endpoints, or no connection: the next tick tries again */ } finally { listBusy = false; }
}

// ================================================================= cards ("Claude zeigt")
let cardList = null;            // latest cards from the agent, newest first (null = not loaded yet)
const SEEN_KEY = 'sd-cards-seen';
const seen = new Set((() => { try { return JSON.parse(localStorage.getItem(SEEN_KEY) || '[]'); } catch (_) { return []; } })());
const markSeen = (id) => {
  seen.add(id);
  try { localStorage.setItem(SEEN_KEY, JSON.stringify([...seen].slice(-40))); } catch (_) {}
};
let popQueue = [];              // cards waiting to be read on the overlay, oldest first
let cardsBox = null;
let cardsTimer = 0;

function buildCardsOverlay() {
  if (cardsBox) return cardsBox;
  cardsBox = h('div', null);
  cardsBox.id = 'sdCards';
  cardsBox.hidden = true;
  cardsBox.addEventListener('click', () => { haptic(); nextCard(); });
  document.body.append(cardsBox);
  return cardsBox;
}

export function cardEl(c, compact = false) {
  const el = h('div', `sd-card lvl-${c.level || 'info'}${compact ? ' compact' : ''}`,
    c.title ? h('div', 'sd-title', rich(c.title)) : null,
    c.body ? bodyEl(c.body) : null,
    itemsEl(c.items));
  return el;
}

function showCards() {
  const box = buildCardsOverlay();
  const c = popQueue[0];
  clearTimeout(cardsTimer);
  if (!c || PREVIEW) { box.hidden = true; return; }
  const head = h('div', 'sdc-head', h('span', 'sda-logo', '✳'), h('b', null, tp('Claude shows')),
    c.source ? h('span', 'sda-ctx', c.source) : null,
    popQueue.length > 1 ? h('span', 'sda-count', tpv('{i} of {n}', { i: 1, n: popQueue.length })) : null,
    h('span', 'sdc-hint', tp('Tap to close')));
  box.replaceChildren(h('div', `sdc-wrap lvl-${c.level || 'info'}`, head, cardEl(c)));
  box.hidden = false;
  // a card nobody taps leaves after two minutes; it stays in the widget
  cardsTimer = setTimeout(() => { for (const x of popQueue) markSeen(x.id); popQueue = []; showCards(); }, 120_000);
}

function nextCard() {
  const c = popQueue.shift();
  if (c) markSeen(c.id);
  showCards();
}

function popCard(c) {
  if (!c || seen.has(c.id) || popQueue.some((x) => x.id === c.id)) return;
  popQueue.push(c);
  undim();
  if (nightOn) setNight(false);
  buzz('0,60');
  showCards();
}

function setCards(items) {
  cardList = items;
  // a card that arrived while the stream was down still pops up, if it is fresh
  const now = agentClock();
  for (const c of [...items].reverse()) if (now - c.at < 120_000) popCard(c);
  const before = popQueue[0];
  popQueue = popQueue.filter((c) => items.some((x) => x.id === c.id));
  if (cardsBox && !cardsBox.hidden && popQueue[0] !== before) showCards();
  emit('streamdesk');
}

let cardsBusy = false;
async function loadCards() {
  if (PREVIEW || cardsBusy) return;
  cardsBusy = true;
  try {
    const res = await api('/streamdesk/card', 'GET', 8000);
    setCards(Array.isArray(res.items) ? res.items : []);
  } catch (_) {} finally { cardsBusy = false; }
}

// ================================================================= live events (main.js handleEvent passes them on)
document.addEventListener('streamdesk-event', (ev) => {
  const e = ev.detail || {};
  const d = e.data || {};
  if (e.kind === 'streamdesk-ask' && d.question) {
    if (!queue.some((q) => q.id === d.question.id) && !finished.has(d.question.id)) setQueue([...queue, d.question]);
    else loadQuestions();
  } else if (e.kind === 'streamdesk-ask-done' && d.id) {
    if (queue.some((q) => q.id === d.id)) drop(d.id); else finished.add(d.id);
  } else if (e.kind === 'streamdesk-card' && d.card) {
    cardList = [d.card, ...(cardList || []).filter((c) => c.id !== d.card.id)].slice(0, 10);
    popCard(d.card);
    emit('streamdesk');
  } else if (e.kind === 'streamdesk-cards') {
    loadCards();
  }
});

// Lists, as the approval cards do: every 5 s while the panel is on screen (the cards less often), and once at start.
let ticks = 0;
setInterval(() => {
  tick();
  if (PREVIEW || idle() || online === false) return;
  if (ticks % 5 === 0) loadQuestions();
  if (ticks % 15 === 0) loadCards();
  ticks++;
}, 1000);

// ================================================================= widget: claude-cards
W['claude-cards'] = {
  needs: ['streamdesk', 'tick'],
  create(box, { o }) {
    const count = Math.max(1, Math.min(10, +o.count || 3));
    let key = '';
    if (cardList === null) loadCards();
    const ageOf = (at) => {
      const s = Math.max(0, Math.round((agentClock() - at) / 1000));
      return s < 60 ? `${s} s` : s < 3600 ? `${Math.floor(s / 60)} min` : `${Math.floor(s / 3600)} h`;
    };
    const render = (kind) => {
      const cards = (cardList || []).slice(0, count);
      const open = queue.filter((q) => !finished.has(q.id));
      const k = JSON.stringify([cards.map((c) => c.id), open.map((q) => q.id)]);
      if (kind === 'tick' && k === key) {
        box.querySelectorAll('[data-at]').forEach((el) => { el.textContent = ageOf(+el.dataset.at); });
        return;
      }
      key = k;
      const title = h('div', 'w-title', '✳ ', o.title || tp('Claude shows'));
      const list = h('div', 'sdw-list');
      for (const q of open) {
        const b = h('button', 'sdw-q', h('span', 'sdw-qlabel', tp('Open question')), h('span', 'sdw-qtext', rich(q.question)), h('span', 'sdw-go', tp('Answer')));
        b.type = 'button';
        b.addEventListener('click', () => { haptic(); reopenQuestion(q.id); });
        list.append(b);
      }
      for (const c of cards) {
        const el = cardEl(c, true);
        el.prepend(h('div', 'sdw-meta', c.source ? h('span', null, c.source) : null, h('span', 'sdw-age', Object.assign(document.createElement('span'), { textContent: ageOf(c.at) }))));
        el.querySelector('.sdw-age span').dataset.at = String(c.at);
        list.append(el);
      }
      if (!open.length && !cards.length) list.append(h('div', 'sdw-empty', h('b', null, tp('No cards from Claude yet')), h('small', null, tp('Ask Claude in Claude Code to show you something on the Fold.'))));
      box.replaceChildren(title, list);
    };
    return { update: render };
  },
};
