// StreamDESK: DESK-Radar widget ("desk-radar"). Where is there something to do across the Git projects under
// ~/Programmierung and the web apps on the server? A header with a traffic light and the counts (sites online, projects
// with open changes, not pushed), then only the projects that need attention, most urgent first (site down, not
// pushed, changes not committed, then the soft hints), and everything in order as one number ("27 projects clean").
// A tap on a row opens its details (files, commits, last commit); nothing runs on the Mac.
// The data is /api/work/radar (StreamDeskRadar.cs): repository names, numbers and site host names, never a path.
import '../streamdesk-radar-de.js';
import { agentClock, api, h, haptic, shortDur, t, tp, tpv } from '../main.js';
import { W } from '../registry.js';

const POLL_MS = 60_000; // the agent checks every 3 (projects) and 5 (sites) minutes; a minute is fresh enough
const POLL_WAITING_MS = 4_000; // until the first check has an answer

// One cache for every radar widget on the panel: two widgets (the full page and the L's upper half) ask once.
const shared = { data: null, failed: false, askedAt: 0, inflight: null };

function load() {
  const now = Date.now();
  const d = shared.data;
  const every = !d || !d.at || d.scanning || (d.sites?.length && !d.sitesAt) ? POLL_WAITING_MS : POLL_MS;
  if (shared.inflight || now - shared.askedAt < every) return shared.inflight;
  shared.askedAt = now;
  shared.inflight = api('/work/radar', 'GET', 6000)
    .then((x) => { if (x && typeof x === 'object') { shared.data = x; shared.failed = false; } })
    .catch(() => { shared.failed = true; })
    .finally(() => { shared.inflight = null; });
  return shared.inflight;
}

const n1 = (n, one, many) => tpv(n === 1 ? one : many, { n });
const agoText = (ts) => {
  const d = agentClock() - ts;
  return d < 60_000 ? t('time.justNow') : t('time.ago', { dur: shortDur(d) });
};
/** Commit age on a row, one unit only: "3 Min.", "2 Std.", "4 T.", "3 Wo.", "5 Mon." (no room for "vor"). */
function ageText(ts) {
  const m = Math.max(0, Math.floor((agentClock() - ts) / 60_000));
  if (m < 1) return tp('now');
  if (m < 60) return tpv('{n} min', { n: m });
  const hr = Math.floor(m / 60);
  if (hr < 24) return tpv('{n} h', { n: hr });
  const d = Math.floor(hr / 24);
  if (d < 14) return tpv('{n} d', { n: d });
  if (d < 61) return tpv('{n} wk', { n: Math.floor(d / 7) });
  return tpv('{n} mo', { n: Math.floor(d / 30) });
}

const SITE_ERRORS = { timeout: 'no answer in time', dns: 'host name not found', tls: 'certificate or TLS error', connect: 'connection refused', error: 'no answer' };
const siteLine = (s) => (s.status != null ? tpv('{host}: status {code}', { host: s.host, code: s.status })
  : tpv('{host}: {why}', { host: s.host, why: tp(SITE_ERRORS[s.error] || SITE_ERRORS.error) }));

/** The traffic light of the whole radar: red (a site is down), orange (not pushed), yellow (open changes), green. */
function lamp(d) {
  if (!d || !d.at) return 'rd-grey';
  if ((d.sites || []).some((s) => !s.up)) return 'rd-red';
  if (d.unpushed > 0) return 'rd-orange';
  if (d.dirty > 0) return 'rd-yellow';
  return 'rd-green';
}

/** The tags of a row: what is wrong, in a few characters each (the words show where there is room). */
function tags(it) {
  const out = [];
  if (it.down?.length) out.push(h('span', 'rd-tag rd-t-site', h('b', null, it.down.length > 1 ? `${it.down.length}×` : ''), tp('Site down')));
  if (it.ahead > 0) out.push(h('span', 'rd-tag rd-t-up', h('b', null, `↑ ${it.ahead}`), h('span', 'rd-w', ' ' + tp('not pushed'))));
  if (it.dirty > 0) out.push(h('span', 'rd-tag rd-t-dirty', h('b', null, `± ${it.dirty}`), h('span', 'rd-w', ' ' + (it.dirty === 1 ? tp('file') : tp('files')))));
  if (it.why === 'noremote') out.push(h('span', 'rd-tag rd-t-soft', tp('no remote')));
  else if (it.upstream === 'none' || it.upstream === 'gone') out.push(h('span', 'rd-tag rd-t-soft rd-w', tp('no upstream')));
  else if (it.upstream === 'detached') out.push(h('span', 'rd-tag rd-t-soft rd-w', tp('detached')));
  if (it.why === 'error') out.push(h('span', 'rd-tag rd-t-soft', tp('not checked')));
  return out;
}

/** The lines of an opened row. */
function details(it) {
  const lines = (it.down || []).map(siteLine);
  if (it.ahead > 0) {
    if (it.upstream === 'none') lines.push(n1(it.ahead, 'No upstream: {n} commit is on no remote', 'No upstream: {n} commits are on no remote'));
    else if (it.upstream === 'gone') lines.push(n1(it.ahead, 'Upstream deleted: {n} commit is on no remote', 'Upstream deleted: {n} commits are on no remote'));
    else if (it.upstream === 'detached') lines.push(n1(it.ahead, 'No branch checked out: {n} commit is on no remote', 'No branch checked out: {n} commits are on no remote'));
    else lines.push(n1(it.ahead, '{n} commit not pushed', '{n} commits not pushed'));
  } else if (it.upstream === 'none' || it.upstream === 'gone') lines.push(tp('The branch has no upstream'));
  if (it.dirty > 0) lines.push(n1(it.dirty, '{n} file with changes not committed', '{n} files with changes not committed'));
  if (it.why === 'noremote') lines.push(tp('No remote: everything is only on this Mac'));
  if (it.why === 'error') lines.push(tp('Git did not answer in time'));
  if (it.last) lines.push(tpv('Last commit {when}', { when: agoText(it.last) }));
  else if (!it.site && it.why !== 'error') lines.push(tp('No commit yet'));
  return lines;
}

W['desk-radar'] = {
  needs: ['tick'],
  create(box, { o }) {
    const showToday = o.today !== false;
    const showNoRemote = o.noRemote !== false;
    const light = h('i', 'rd-lamp rd-grey');
    const pills = h('span', 'rd-pills');
    const list = h('div', 'rd-list');
    const foot = h('div', 'rd-foot');
    box.append(h('div', 'rd-head', light, h('span', 'rd-title', tp('DESK radar')), pills), list, foot);
    let open = null; // the name of the opened row
    let sig = '';
    let timesAt = 0;

    const pill = (cls, long, short) => h('span', `rd-pill ${cls}`, h('i'), h('span', 'rd-l', long), short ? h('span', 'rd-s', short) : null);

    const row = (it) => {
      const isOpen = open === it.name;
      const el = h('button', `rd-row rd-${it.why}${isOpen ? ' rd-open' : ''}`,
        h('span', 'rd-name', it.name),
        h('span', 'rd-tags', ...tags(it)),
        h('span', 'rd-age', it.last ? ageText(it.last) : ''),
        isOpen ? h('span', 'rd-detail', ...details(it).map((x) => h('span', null, x))) : null);
      el.type = 'button';
      el.setAttribute('aria-expanded', String(isOpen));
      el.title = details(it).join(' · ');
      el.addEventListener('click', () => { haptic(); open = isOpen ? null : it.name; sig = ''; render(); });
      return el;
    };

    function render() {
      const d = shared.data;
      const items = (d?.items || []).filter((it) => showNoRemote || it.why !== 'noremote');
      const next = JSON.stringify([d, shared.failed, open, items.length]);
      if (next === sig) {
        // nothing new: only the times move (every half minute is plenty)
        if (Date.now() - timesAt > 30_000) { timesAt = Date.now(); sig = ''; render(); }
        return;
      }
      sig = next;
      timesAt = Date.now();
      box.classList.toggle('rd-many', items.length > 6);
      light.className = 'rd-lamp ' + lamp(d);

      if (!d) {
        pills.replaceChildren();
        foot.replaceChildren();
        list.replaceChildren(h('div', 'empty rd-empty', shared.failed ? tp('The radar has no answer from the Mac') : tp('The radar is checking your projects…')));
        return;
      }

      // header: sites, open changes, not pushed (a count of 0 stays away: calm when all is well)
      const sites = d.sites || [];
      const down = sites.filter((s) => !s.up).length;
      const p = [];
      if (sites.length && !d.sitesAt) p.push(pill('rd-p-wait', tp('checking sites…')));
      else if (down) p.push(pill('rd-p-red', n1(down, '{n} site down', '{n} sites down')));
      else if (sites.length) p.push(pill('rd-p-ok', tpv('{up}/{all} online', { up: sites.length - down, all: sites.length })));
      if (d.dirty > 0) p.push(pill('rd-p-dirty', n1(d.dirty, '{n} project with open changes', '{n} projects with open changes'), tpv('{n} open', { n: d.dirty })));
      if (d.unpushed > 0) p.push(pill('rd-p-up', tpv('{n} not pushed', { n: d.unpushed })));
      pills.replaceChildren(...p);

      // the list: only what needs attention
      if (d.git === false) list.replaceChildren(h('div', 'empty rd-empty', tp('Git was not found on the Mac')));
      else if (!d.at) list.replaceChildren(h('div', 'empty rd-empty', tp('The radar is checking your projects…')));
      else if (!d.repos && !items.length) list.replaceChildren(h('div', 'empty rd-empty', tp('No Git projects found in “Programmierung”')));
      else if (!items.length) {
        list.replaceChildren(h('div', 'rd-allgood', h('span', 'rd-check', '✓'), h('b', null, tp('All clean')),
          h('span', null, [n1(d.repos, '{n} project', '{n} projects'), sites.length ? tpv('{up}/{all} sites online', { up: sites.length - down, all: sites.length }) : null].filter(Boolean).join(' · '))));
      } else list.replaceChildren(...items.map(row));

      // footer: the clean ones as a number, today's projects, the age of the data
      const shownRepos = items.filter((it) => !it.site).length;
      const clean = Math.max(0, (d.repos || 0) - shownRepos);
      const today = showToday ? d.today || [] : [];
      foot.replaceChildren(...[
        items.length && d.at ? h('span', 'rd-clean', h('i', null, '✓'), n1(clean, '{n} project clean', '{n} projects clean')) : null,
        today.length ? h('span', 'rd-today', h('em', null, tp('active today:')), ' ', today.join(', ')) : null,
        h('span', 'rd-stand', d.scanning ? tp('checking…') : d.at ? tpv('as of {when}', { when: agoText(d.at) }) : ''),
      ].filter(Boolean));
    }

    return {
      update() {
        load()?.then(render);
        render();
      },
    };
  },
};
