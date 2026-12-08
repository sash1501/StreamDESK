// StreamDESK: FamilyDESK on the panel. Two widgets read the same data, FamilyDESK's family-wide view through the agent
// (GET /api/family → { configured, error, at, data } with data = FamilyDESK's /api/panel answer, StreamDeskFamily.cs):
//  - "family": who finishes school when (today, or the next school day once everyone is done), shopping list,
//    next countdown, holidays, open family tasks;
//  - "schultag": one person's school day (normally the teacher's own): the lesson now with a countdown to the bell,
//    the next one, the day's lessons as a strip, tomorrow in the evening, the next holidays.
// Times from FamilyDESK are "HH:MM" in local (Berlin) time; the phone is in the same time zone.
import '../streamdesk-family-de.js';
import { api, h, tp } from '../main.js';
import { W } from '../registry.js';

const POLL_MS = 60_000;
let F = null, loadedAt = 0, loading = null;
async function load() {
  if (loading) return loading;
  if (Date.now() - loadedAt < POLL_MS - 500) return F;
  loading = (async () => {
    try { F = await api('/family', 'GET', 12000); } catch (_) { /* keep the last answer */ }
    loadedAt = Date.now();
    loading = null;
    return F;
  })();
  return loading;
}

const mins = (hhmm) => { const m = /^(\d{1,2}):(\d{2})/.exec(hhmm || ''); return m ? +m[1] * 60 + +m[2] : null; };
const nowMins = () => { const d = new Date(); return d.getHours() * 60 + d.getMinutes() + d.getSeconds() / 60; };
const dur = (m) => {
  m = Math.max(0, Math.round(m));
  if (m < 60) return `${m} Min.`;
  const hh = Math.floor(m / 60), mm = m % 60;
  return mm ? `${hh} Std. ${mm} Min.` : `${hh} Std.`;
};
const days = (n) => (n === 0 ? 'heute' : n === 1 ? 'morgen' : `in ${n} Tagen`);
const persons = (tag) => (tag && Array.isArray(tag.personen) ? tag.personen : []);
const blocksOf = (p) => (p && Array.isArray(p.bloecke) ? p.bloecke : []);
const lessonText = (b) => [b.titel, b.zusatz].filter(Boolean).join(' · ');

/** A message line for a widget without data (not set up, no answer). */
function problem(r) {
  if (!r) return tp('Loading…');
  if (r.error && !r.data) return tp(r.error);
  if (!r.data) return tp('No data yet');
  return null;
}

/** "Ferien": the next holidays as one line. */
function holidayLine(d) {
  const f = d?.ferien;
  if (!f || !f.name) return '';
  if (f.laufen) return `🏖 ${f.name} bis ${shortDate(f.bis)}`;
  return typeof f.tage === 'number' ? `🏖 ${f.name} ${days(f.tage)}` : `🏖 ${f.name} ab ${shortDate(f.ab)}`;
}
function shortDate(iso) { const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso || ''); return m ? `${+m[3]}.${+m[2]}.` : iso || ''; }

// ---------------------------------------------------------------- family
/** The state of one person on a day as a short line. */
function personLine(p, live) {
  const bl = blocksOf(p);
  const last = bl[bl.length - 1];
  const first = bl[0];
  const cur = bl.find((b) => b.laeuft);
  switch (live ? p.status : (bl.length ? 'vor' : 'frei')) {
    case 'laufend': return { cls: 'on', main: `Schule bis ${p.schluss || last?.bis || '?'}`, sub: cur ? lessonText(cur) : '' };
    case 'pause': return { cls: 'on', main: `Pause · bis ${p.schluss || last?.bis || '?'}`, sub: '' };
    case 'vor': return bl.length ? { cls: '', main: `${first.von}–${p.schluss || last.bis}`, sub: `${bl.length} ${bl.length === 1 ? 'Block' : 'Blöcke'}` } : { cls: 'off', main: 'frei', sub: '' };
    case 'fertig': return { cls: 'done', main: `fertig seit ${p.schluss || last?.bis || ''}`, sub: '' };
    default: return { cls: 'off', main: p.status === 'frei' || !bl.length ? 'frei' : '', sub: '' };
  }
}

W.family = {
  needs: ['tick'],
  create(box, { o }) {
    const title = h('span', 'fd-title', String(o.title || '').trim() || 'Familie');
    const day = h('span', 'fd-day');
    const list = h('div', 'fd-list');
    const chips = h('div', 'fd-chips');
    const msg = h('div', 'fd-msg');
    box.append(h('div', 'fd-head', title, day), list, chips, msg);
    let sig = '';
    const render = () => {
      const r = F;
      const p = problem(r);
      msg.hidden = !p; msg.textContent = p || '';
      if (p) { list.replaceChildren(); chips.replaceChildren(); day.textContent = ''; sig = ''; return; }
      const d = r.data;
      let tag = d.tag, live = !!tag?.istHeute;
      const people = persons(tag).filter((x) => o.teachers !== false || !x.lehrkraft);
      // everyone done (or a day off): show the next school day
      const allDone = !people.length || people.every((x) => x.status === 'fertig' || x.status === 'frei');
      if (allDone && d.naechsterTag && persons(d.naechsterTag).length) { tag = d.naechsterTag; live = false; }
      const shown = persons(tag).filter((x) => o.teachers !== false || !x.lehrkraft);
      const key = JSON.stringify([tag, live, d.einkauf, d.countdowns?.[0], d.ferien, d.aufgaben, d.garten, Math.floor(nowMins())]);
      if (key === sig) return;
      sig = key;
      day.textContent = tag?.label || (live ? 'Heute' : '');
      // people without school that day share one quiet line at the end, so the others get the room
      const free = shown.filter((x) => !blocksOf(x).length);
      const busy = shown.filter((x) => blocksOf(x).length);
      list.classList.toggle('fd-many', busy.length > 3);
      const freeRow = free.length ? h('div', 'fd-free', h('span', null, 'frei'),
        ...free.map((x) => h('span', 'fd-free-who', `${x.emoji || '🙂'} ${x.name}`))) : null;
      list.replaceChildren(...(busy.length ? busy.map((x) => {
        const l = personLine(x, live);
        const row = h('div', `fd-row fd-${l.cls || 'plain'}`,
          h('span', 'fd-who', h('span', 'fd-emoji', x.emoji || '🙂'), h('span', 'fd-name', x.name)),
          h('span', 'fd-state', h('b', null, l.main), l.sub ? h('small', null, l.sub) : null));
        if (x.farbe) row.style.setProperty('--fd-c', x.farbe);
        return row;
      }).concat(freeRow || []) : [h('div', 'fd-empty', live ? 'Heute keine Schule' : 'Keine Schule')]));
      const c = [];
      if (o.shopping !== false && d.einkauf && d.einkauf.anzahl > 0) c.push(h('span', 'fd-chip', `🛒 ${d.einkauf.anzahl}`, h('small', null, (d.einkauf.erste || []).join(', '))));
      const cd = (d.countdowns || [])[0];
      if (o.countdown !== false && cd) c.push(h('span', 'fd-chip', `${cd.emoji || '⏳'} ${cd.titel}`, h('small', null, typeof cd.tage === 'number' ? days(cd.tage) : shortDate(cd.datum))));
      const hl = holidayLine(d);
      if (o.holidays !== false && hl) c.push(h('span', 'fd-chip', hl));
      if (o.tasks !== false && d.aufgaben?.offenFuerAlle > 0) c.push(h('span', 'fd-chip', `✅ ${d.aufgaben.offenFuerAlle}`, h('small', null, 'offen für alle')));
      const g = d.garten;
      if (o.garden !== false && g && g.ziel > 0) c.push(h('span', 'fd-chip', `🌱 ${g.familieMinuten}/${g.ziel}`, h('small', null, 'Min. Familienzeit')));
      chips.replaceChildren(...c);
      chips.hidden = !c.length;
    };
    return { update: () => { load().then(render); render(); } };
  },
};

// ---------------------------------------------------------------- school day
function pick(tag, name) {
  const ps = persons(tag);
  const want = String(name || '').trim().toLowerCase();
  return (want && ps.find((p) => (p.name || '').toLowerCase() === want)) || ps.find((p) => p.lehrkraft) || ps[0] || null;
}

W.schultag = {
  needs: ['tick'],
  create(box, { o }) {
    const head = h('div', 'st-head', h('span', 'st-title', String(o.title || '').trim() || 'Schultag'), h('span', 'st-day'));
    const now = h('div', 'st-now');
    const bar = h('div', 'st-bar', h('i'));
    const next = h('div', 'st-next');
    const strip = h('div', 'st-strip');
    const foot = h('div', 'st-foot');
    const msg = h('div', 'fd-msg');
    box.append(head, now, bar, next, strip, foot, msg);
    let sig = '';
    const render = () => {
      const r = F;
      const p = problem(r);
      msg.hidden = !p; msg.textContent = p || '';
      if (p) { for (const e of [now, next, strip, foot]) e.replaceChildren(); bar.hidden = true; sig = ''; return; }
      const d = r.data;
      const t = nowMins();
      const key = JSON.stringify([d.tag, d.naechsterTag, d.ferien, Math.floor(t * 2)]);
      if (key === sig) return;
      sig = key;
      const tag = d.tag;
      const me = pick(tag, o.person);
      const bl = tag?.istHeute && tag?.istSchultag ? blocksOf(me) : [];
      head.lastChild.textContent = me ? `${me.emoji || ''} ${me.name}`.trim() : '';
      let big = '', small = '', after = '', progress = null, state = 'off', stripBlocks = bl, stripNext = false;
      const cur = bl.find((b) => mins(b.von) <= t && t < mins(b.bis));
      const upcoming = bl.find((b) => mins(b.von) > t);
      if (cur) {
        state = 'on';
        big = lessonText(cur) || 'Unterricht';
        const left = mins(cur.bis) - t;
        small = `${cur.raum ? cur.raum + ' · ' : ''}noch ${dur(left)} (bis ${cur.bis})`;
        progress = 1 - left / Math.max(1, mins(cur.bis) - mins(cur.von));
        if (upcoming) after = `danach ${upcoming.von}: ${lessonText(upcoming)}${upcoming.raum ? ' · ' + upcoming.raum : ''}`;
        else after = 'danach Schulschluss';
      } else if (upcoming) {
        const wait = mins(upcoming.von) - t;
        const before = !bl.some((b) => mins(b.bis) <= t);
        state = 'wait';
        big = before ? `Erste Stunde in ${dur(wait)}` : wait > 30 ? `Freistunde · noch ${dur(wait)}` : `Pause · noch ${dur(wait)}`;
        small = `${upcoming.von}: ${lessonText(upcoming)}${upcoming.raum ? ' · ' + upcoming.raum : ''}`;
      } else {
        // the day is over, or no school today: tomorrow (the next school day) in its place
        const nt = d.naechsterTag;
        const tm = pick(nt, o.person);
        const nb = blocksOf(tm);
        big = bl.length ? 'Schulschluss 🎉' : 'Heute frei';
        if (nb.length) {
          small = `${nt.label || 'Nächster Schultag'}: ${nb[0].von}–${nb[nb.length - 1].bis}, ${nb.length} ${nb.length === 1 ? 'Block' : 'Blöcke'}`;
          // the strip shows that day's lessons (today's are over and of no use any more)
          stripBlocks = nb; stripNext = true;
        }
      }
      box.dataset.state = state;
      now.replaceChildren(h('b', 'st-big', big), small ? h('span', 'st-small', small) : '');
      bar.hidden = progress == null;
      if (progress != null) bar.firstChild.style.width = `${Math.round(Math.min(1, Math.max(0, progress)) * 100)}%`;
      next.textContent = after;
      next.hidden = !after;
      strip.replaceChildren(...stripBlocks.map((b) => {
        const st = stripNext ? 'next' : mins(b.bis) <= t ? 'past' : mins(b.von) <= t ? 'cur' : 'next';
        return h('span', `st-chip st-${st}`, h('small', null, b.von), h('b', null, b.titel || ''), b.zusatz ? h('small', null, b.zusatz) : null);
      }));
      strip.hidden = !stripBlocks.length;
      const hl = holidayLine(d);
      foot.textContent = o.holidays !== false ? hl : '';
      foot.hidden = !foot.textContent;
    };
    return { update: () => { load().then(render); render(); } };
  },
};
