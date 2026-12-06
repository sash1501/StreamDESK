// StreamDESK: Agenten-Leitstand widget ("leitstand") and the frame light.
// Every running Claude Code session is a tile: project, session name, a state chip (working / waiting for you / done),
// what it does right now and since when. The data is the agent's "work" frame: D.work.sessions (the session monitor)
// and D.work.leitstand (StreamDeskLeitstand.cs: the last tool per session from the Claude Code hooks, and the project).
// Independent of the widget, the screen edge glows orange while any Claude session waits for you (body.sd-waiting).
import '../streamdesk-leitstand-de.js';
import { D, agentClock, approvals, cfg, focusApproval, h, haptic, nightOn, online, shortDur, toast, tp, tpv } from '../main.js';
import { W } from '../registry.js';

const IDLE_DIM_MS = 30 * 60_000; // an idle tile fades after half an hour
const ORDER = { waiting: 0, busy: 1, done: 2, ready: 2 };
const clip = (s, n) => (s && s.length > n ? s.slice(0, n - 1) + '…' : s || '');
const firstLine = (s) => String(s || '').split('\n')[0].trim();

/** The approval card waiting for this Claude session, if the phone has one. */
const approvalOf = (s) => {
  const raw = s.id.startsWith('claude:') ? s.id.slice(7) : s.id;
  return approvals.find((a) => a.session === raw && /claude/i.test(a.source || ''));
};

/** "bearbeitet main.js": the activity line for a tool and its short target (from the agent). */
function verb(tool, target) {
  const x = target || '';
  switch (tool) {
    case 'Edit': case 'MultiEdit': case 'NotebookEdit': return x ? tpv('Editing {x}', { x }) : tpv('Using {x}', { x: tool });
    case 'Write': return x ? tpv('Writing {x}', { x }) : tpv('Using {x}', { x: tool });
    case 'Read': case 'NotebookRead': case 'LS': return x ? tpv('Reading {x}', { x }) : tpv('Using {x}', { x: tool });
    case 'Bash': return x ? tpv('Running: {x}', { x }) : tp('Running a command');
    case 'Grep': case 'Glob': return x ? tpv('Searching: {x}', { x }) : tpv('Using {x}', { x: tool });
    case 'WebSearch': return tpv('Searching the web: {x}', { x });
    case 'WebFetch': return tpv('Fetching {x}', { x: x || 'Web' });
    case 'Task': case 'Agent': return tpv('Delegating: {x}', { x });
    case 'TodoWrite': return tp('Planning the next steps');
    default: return tpv('Using {x}', { x: x || (tool || '').replace(/^mcp__/, '').replace(/__/g, ' › ') });
  }
}

/** One tile's view model: state, texts and the time its state began (agent clock). */
function model(s, lt) {
  const a = approvalOf(s);
  const l = lt || {};
  let state;
  if (s.status === 'waiting' || a) state = 'waiting';
  else if (s.status === 'busy' || s.status === 'shell') state = 'busy';
  // a session that never did anything since it was opened is ready, not done
  else state = !l.at && !l.stopAt && s.startedAt && s.since - s.startedAt < 15_000 ? 'ready' : 'done';
  const since = state === 'waiting' && a && !(s.status === 'waiting') ? a.createdAt || s.since : s.since;
  const did = l.tool ? verb(l.tool, l.target) : '';
  let act = '';
  if (state === 'waiting') {
    if (a && a.kind === 'question') act = tp('Has a question for you');
    else if (a) act = tpv('Needs your OK: {x}', { x: [tp(a.tool || ''), clip(a.description || firstLine(a.detail), 80)].filter(Boolean).join(' · ') });
    else act = s.waitingFor ? firstLine(s.waitingFor) : tp('This session waits for your answer at the Mac.');
  } else if (state === 'busy') act = did && (l.at || 0) >= (l.promptAt || 0) ? did : tp('Thinking…');
  else if (did) act = tpv('Last: {x}', { x: did });
  const project = l.project || s.project || s.name;
  const name = s.title || s.name || '';
  return {
    id: s.id, state, since, act, project, approval: a,
    name: name && name !== project ? name : '',
    stale: (state === 'done' || state === 'ready') && agentClock() - since > IDLE_DIM_MS,
  };
}

/** Claude sessions as tile models: waiting first, then working, then idle by recency. */
function models() {
  const sessions = (D.work?.sessions || []).filter((s) => s.tool === 'claude');
  const lt = D.work?.leitstand || {};
  return sessions.map((s) => model(s, lt[s.id]))
    .sort((a, b) => ORDER[a.state] - ORDER[b.state] || b.since - a.since);
}

const STATE_TEXT = { waiting: 'waiting for you', busy: 'working', done: 'done', ready: 'ready' };
const sinceText = (since) => {
  const d = agentClock() - since;
  return !since || d < 60_000 ? tp('just now') : tpv('for {d}', { d: shortDur(d) });
};

W.leitstand = {
  needs: ['work', 'tick'],
  create(box) {
    const sum = h('span', 'lt-sum');
    const grid = h('div', 'lt-grid');
    box.append(h('div', 'lt-head', h('span', 'lt-title', tp('Agent control tower')), sum), grid);
    let sig = '';
    let times = []; // [element, since] of the tiles on screen, so the clock moves them without a rebuild

    const tile = (m) => {
      const time = h('span', 'lt-time', sinceText(m.since));
      times.push([time, m.since]);
      const el = h('button', `lt-tile lt-${m.state}${m.stale ? ' lt-stale' : ''}`,
        h('span', 'lt-top', h('span', 'lt-proj', m.project), h('span', 'lt-chip', h('i'), h('b', null, tp(STATE_TEXT[m.state])))),
        m.name ? h('span', 'lt-name', m.name) : null,
        h('span', 'lt-act', m.act),
        time);
      el.type = 'button';
      el.title = [m.project, m.name, m.act].filter(Boolean).join(' · ');
      if (m.state === 'waiting') {
        el.addEventListener('click', () => {
          haptic();
          // the prompt of this session in front (the card shows over everything); without one it is answered at the Mac
          const a = approvalOf({ id: m.id });
          if (!a || !focusApproval(a.id)) toast(tp('This session waits for your answer at the Mac.'), 'warn', tp('Answer at the Mac'));
        });
      }
      return el;
    };

    const render = () => {
      const list = models();
      const next = JSON.stringify(list.map((m) => [m.id, m.state, m.act, m.project, m.name, m.stale, m.since]));
      if (next !== sig) {
        sig = next;
        times = [];
        grid.classList.toggle('lt-few', list.length > 0 && list.length <= 2);
        grid.replaceChildren(...(list.length ? list.map(tile) : [h('div', 'empty lt-empty', tp('No Claude session running'))]));
        const n = { waiting: 0, busy: 0, done: 0 };
        for (const m of list) n[m.state === 'ready' ? 'done' : m.state]++;
        sum.replaceChildren(
          ...[['waiting', tpv('{n} waiting for you', { n: n.waiting })], ['busy', tp('working')], ['done', tpv('{n} done', { n: n.done })]]
            .filter(([k]) => n[k] > 0)
            .map(([k, label]) => { const c = h('span', 'lt-count lt-' + k, h('i'), String(n[k])); c.title = label; return c; }));
      } else {
        for (const [el, since] of times) { const t = sinceText(since); if (el.textContent !== t) el.textContent = t; }
      }
    };
    return { update: render };
  },
};

// ---------------------------------------------------------------- frame light, finish chime (whole panel)
const reduced = () => !!(window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches);
let frame = null, pulse = 0, lastWork = null, lastApprovals = '';
const prevStatus = new Map();

/** True when an enabled page has a control tower whose chime is on (option "sound", on by default). */
function soundWanted() {
  return (cfg.pages || []).some((p) => p.enabled !== false
    && (p.widgets || []).some((w) => w.type === 'leitstand' && w.options?.sound !== false));
}

// One AudioContext, suspended again after the tone (the panel runs all day); main.js keeps its own for timers.
let audio = null, audioIdle = 0;
function softChime() {
  try {
    if (nightOn) return;
    const Ctx = window.AudioContext || window.webkitAudioContext;
    if (!Ctx) return;
    if (!audio) audio = new Ctx();
    if (audio.state === 'suspended') audio.resume().catch(() => {});
    const t0 = audio.currentTime + 0.03;
    // two soft sine notes a fifth apart, each fading out slowly: a gong, not a beep
    [[659.25, 0], [987.77, 0.16]].forEach(([freq, delay]) => {
      const at = t0 + delay, osc = audio.createOscillator(), gain = audio.createGain();
      osc.type = 'sine';
      osc.frequency.setValueAtTime(freq, at);
      gain.gain.setValueAtTime(0.0001, at);
      gain.gain.linearRampToValueAtTime(0.12, at + 0.03);
      gain.gain.exponentialRampToValueAtTime(0.0001, at + 1.1);
      osc.connect(gain);
      gain.connect(audio.destination);
      osc.start(at);
      osc.stop(at + 1.15);
    });
    clearTimeout(audioIdle);
    const ctx = audio;
    audioIdle = setTimeout(() => { try { if (ctx.state === 'running') ctx.suspend().catch(() => {}); } catch (_) {} }, 2500);
  } catch (_) {}
}

function watch() {
  const work = D.work;
  // the approval ids and the connection go into the key: an agent that went away leaves an old frame behind, and
  // that must not keep the edge glowing
  const ap = approvals.map((a) => a.id).join(',') + (online === false ? '|off' : '');
  if (work !== lastWork || ap !== lastApprovals) {
    const first = lastWork === null;
    lastWork = work;
    lastApprovals = ap;
    const sessions = (work?.sessions || []).filter((s) => s.tool === 'claude');
    const waiting = online !== false && sessions.some((s) => s.status === 'waiting' || approvalOf(s));
    document.body.classList.toggle('sd-waiting', waiting);
    if (waiting && !frame) { frame = h('div', null); frame.id = 'sd-frame'; frame.setAttribute('aria-hidden', 'true'); document.body.append(frame); }
    // busy → idle: a session is done. main.js already vibrates and shows its toast for that (notifyTransitions), and plays
    // its own finish sound when Settings › Display has it on; the control tower adds its soft chime otherwise.
    let finished = false;
    for (const s of sessions) {
      const before = prevStatus.get(s.id);
      if (!first && before && (before === 'busy' || before === 'shell') && s.status === 'idle') finished = true;
      prevStatus.set(s.id, s.status);
    }
    for (const id of [...prevStatus.keys()]) if (!sessions.some((s) => s.id === id)) prevStatus.delete(id);
    if (finished && soundWanted() && !cfg.display?.finishSound) softChime();
  }
  // the glow breathes by a class flip and a CSS transition (no endless animation: the panel avoids those, see beat() in
  // main.js); it rests while the panel is hidden, on the night screen and with reduced motion
  const breathe = document.body.classList.contains('sd-waiting') && !document.hidden && !nightOn && !reduced();
  if (breathe && ++pulse % 2 === 0) document.body.classList.toggle('sd-pulse');
  else if (!breathe) document.body.classList.remove('sd-pulse');
}
// main.js is still loading while this module runs (import cycle): start once it has
setTimeout(() => setInterval(watch, 750), 0);
