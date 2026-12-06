#!/usr/bin/env node
// StreamDESK MCP server: lets Claude Code use the Fold. It shows cards, asks questions with buttons, sends notifications,
// switches pages and builds its own pages (ids starting with "claude-") through the PhoneBox agent on this Mac.
//
// No dependencies: MCP over stdio is newline-delimited JSON-RPC 2.0, written out by hand below. Node 22 or newer.
// Everything that is not a protocol message goes to stderr; stdout belongs to the protocol.
//
//   claude mcp add --scope user streamdesk -- node /absolute/path/to/mcp/streamdesk-mcp.mjs
//
// Environment: STREAMDESK_URL (default http://127.0.0.1:8765), STREAMDESK_TOKEN (optional: the agent's webhook key,
// sent as "Authorization: Bearer"; only needed for an agent on another machine, and that one only takes cards,
// questions, notifications and page switches).
import { readFileSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const SERVER = { name: 'streamdesk', title: 'StreamDESK (Fold)', version: '1.0.0' };
const PROTOCOLS = ['2025-06-18', '2025-03-26', '2024-11-05'];
const BASE = (process.env.STREAMDESK_URL || 'http://127.0.0.1:8765').replace(/\/+$/, '');
const TOKEN = process.env.STREAMDESK_TOKEN || '';
// The agent's local port accepts browsers only from its own settings page; these are the headers that page's fetches
// carry (Fetch Metadata). They also let GET /api/settings return the full settings, so a save keeps every secret.
const AGENT_HEADERS = {
  'Sec-Fetch-Site': 'same-origin',
  'Sec-Fetch-Mode': 'cors',
  'Sec-Fetch-Dest': 'empty',
  ...(TOKEN ? { Authorization: `Bearer ${TOKEN}` } : {}),
};
const COLS = 12, ROWS = 6;
const PAGE_PREFIX = 'claude-';

const log = (...a) => process.stderr.write(`[streamdesk-mcp] ${a.join(' ')}\n`);

// ---------------------------------------------------------------- agent HTTP
class AgentError extends Error {}

async function agent(method, path, { body, headers = {}, timeoutMs = 15_000, signal } = {}) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(new Error('timeout')), timeoutMs);
  const onAbort = () => ctl.abort(signal.reason);
  if (signal) { if (signal.aborted) onAbort(); else signal.addEventListener('abort', onAbort, { once: true }); }
  let res;
  try {
    res = await fetch(BASE + path, {
      method,
      headers: { ...AGENT_HEADERS, ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}), ...headers },
      body: body === undefined ? undefined : typeof body === 'string' ? body : JSON.stringify(body),
      signal: ctl.signal,
    });
    const text = await res.text();
    let json = null;
    try { json = text ? JSON.parse(text) : null; } catch (_) {}
    return { status: res.status, ok: res.ok, json, text, headers: res.headers };
  } catch (e) {
    if (signal?.aborted) throw e;
    if (ctl.signal.aborted) throw new AgentError(`Der StreamDESK-Agent (${BASE}) hat nicht rechtzeitig geantwortet.`);
    throw new AgentError(`Der StreamDESK-Agent ist unter ${BASE} nicht erreichbar (${e.cause?.code || e.message}). Läuft PhoneBox auf dem Mac?`);
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener('abort', onAbort);
  }
}

/** The agent's error in words; a 404 on a StreamDESK path means an agent without this feature. */
function agentFailure(r, what) {
  const detail = r.json?.error || (r.text && r.text.length < 300 ? r.text : '');
  if (r.status === 404 && what.startsWith('/api/streamdesk'))
    return `Der laufende PhoneBox-Agent kennt ${what} nicht. Er ist älter als diese Funktion: installiere den StreamDESK-Agenten neu (scripts/streamdesk-agent.sh).`;
  if (r.status === 403) return `Der Agent hat die Anfrage abgelehnt (403).${TOKEN ? '' : ' Von einem anderen Rechner aus brauchst du STREAMDESK_TOKEN (den Webhook-Schlüssel).'}`;
  return `Der Agent hat mit ${r.status} geantwortet${detail ? `: ${detail}` : ''}.`;
}

async function agentJson(method, path, opts) {
  const r = await agent(method, path, opts);
  if (!r.ok) throw new AgentError(agentFailure(r, path.split('?')[0]));
  return r;
}

// ---------------------------------------------------------------- settings and the widget catalog
async function loadSettings() {
  const r = await agentJson('GET', '/api/settings');
  if (!r.json || !Array.isArray(r.json.pages)) throw new AgentError('Die Einstellungen des Agenten haben kein Seitenverzeichnis (pages).');
  return { settings: r.json, version: r.headers.get('x-config-version') };
}

let catalogCache = null;
/** Widget types: the agent's catalog joined with widgets.json next to this script (the repo's, possibly newer). */
async function widgetCatalog() {
  if (catalogCache) return catalogCache;
  const byType = new Map();
  try {
    const local = JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), '..', 'agent', 'PhoneBox.Agent', 'widgets.json'), 'utf8'));
    for (const w of local) if (w && typeof w.type === 'string') byType.set(w.type, w);
  } catch (e) { log('widgets.json not read:', e.message); }
  try {
    const r = await agent('GET', '/api/catalog');
    if (r.ok && Array.isArray(r.json?.widgets)) for (const w of r.json.widgets) if (w && typeof w.type === 'string' && !byType.has(w.type)) byType.set(w.type, w);
  } catch (e) { log('catalog not read:', e.message); }
  if (byType.size) catalogCache = byType;
  return byType;
}

// ---------------------------------------------------------------- tools
const project = () => basename(process.env.CLAUDE_PROJECT_DIR || process.cwd()) || undefined;
const text = (t) => ({ content: [{ type: 'text', text: t }] });
const fail = (t) => ({ content: [{ type: 'text', text: t }], isError: true });
const str = (v) => (typeof v === 'string' ? v.trim() : v == null ? '' : String(v).trim());

const TOOLS = [
  {
    name: 'streamdesk_show',
    title: 'Auf dem Fold zeigen',
    description: 'Zeigt eine Karte („Claude zeigt“) auf dem StreamDESK-Panel (Galaxy Z Fold neben dem Mac): Titel, kurzer Text und optional Schlüssel/Wert-Zeilen. Gut für Ergebnisse, Zusammenfassungen, Checklisten und Statusmeldungen, die der Nutzer nebenbei lesen soll. Der Text kann einfache Zeilen, Aufzählungen ("- "), **fett** und `code` enthalten. Kurz halten: das Display ist klein.',
    inputSchema: {
      type: 'object',
      properties: {
        title: { type: 'string', description: 'Überschrift, kurz (bis 120 Zeichen).' },
        body: { type: 'string', description: 'Text der Karte; Zeilen, "- " für Aufzählungen, **fett**, `code`. Bis 4000 Zeichen.' },
        items: {
          type: 'array', maxItems: 20, description: 'Optionale Schlüssel/Wert-Zeilen, z. B. {"label":"Tests","value":"42/42"}.',
          items: { type: 'object', properties: { label: { type: 'string' }, value: { type: 'string' } }, required: ['value'] },
        },
        level: { type: 'string', enum: ['info', 'ok', 'warn', 'error'], description: 'Farbe der Karte (Standard info).' },
      },
      required: ['title'],
    },
  },
  {
    name: 'streamdesk_ask',
    title: 'Auf dem Fold fragen',
    description: 'Stellt dem Nutzer eine Frage auf dem Fold, mit 2 bis 6 großen Antwort-Knöpfen, und wartet auf seinen Tipp. Gibt den Text der gewählten Antwort zurück, oder dass keine Antwort kam. Nutze das für kurze Entscheidungen („Variante A oder B?“), während der Nutzer weiterarbeitet; die Antworten kurz halten (bis 80 Zeichen).',
    inputSchema: {
      type: 'object',
      properties: {
        question: { type: 'string', description: 'Die Frage, kurz (bis 300 Zeichen).' },
        options: { type: 'array', minItems: 2, maxItems: 6, items: { type: 'string' }, description: '2 bis 6 Antworten, je bis 80 Zeichen, alle verschieden.' },
        detail: { type: 'string', description: 'Optional: ein, zwei Sätze Kontext unter der Frage.' },
        timeout_sec: { type: 'integer', minimum: 10, maximum: 900, description: 'Wie lange gewartet wird (Standard 180 s, höchstens 900).' },
      },
      required: ['question', 'options'],
    },
  },
  {
    name: 'streamdesk_notify',
    title: 'Hinweis auf dem Fold',
    description: 'Schickt einen kurzen Hinweis (Toast mit Vibration) auf das Fold, z. B. „Build fertig“. Er verschwindet nach ein paar Sekunden und landet in der Liste der Benachrichtigungen.',
    inputSchema: {
      type: 'object',
      properties: {
        text: { type: 'string', description: 'Der Hinweis.' },
        title: { type: 'string', description: 'Optionale Überschrift.' },
      },
      required: ['text'],
    },
  },
  {
    name: 'streamdesk_goto',
    title: 'Seite auf dem Fold öffnen',
    description: 'Wechselt das Fold sofort auf eine Seite, per Seiten-ID oder Titel (siehe streamdesk_pages).',
    inputSchema: { type: 'object', properties: { page: { type: 'string', description: 'Seiten-ID (z. B. "home", "claude-turnier") oder Titel.' } }, required: ['page'] },
  },
  {
    name: 'streamdesk_pages',
    title: 'Seiten des Folds',
    description: 'Listet die Seiten des StreamDESK-Panels (ID, Titel, Widgets). Mit widget_types=true zusätzlich die Widget-Typen mit Standardgröße und Optionen, die streamdesk_put_page versteht.',
    inputSchema: { type: 'object', properties: { widget_types: { type: 'boolean', description: 'Auch die Widget-Typen auflisten.' } } },
  },
  {
    name: 'streamdesk_put_page',
    title: 'Eigene Seite anlegen',
    description: `Legt eine Seite auf dem Fold an oder ersetzt sie. Nur Seiten, deren ID mit "${PAGE_PREFIX}" beginnt, alle anderen Seiten bleiben unangetastet. Das Raster ist ${COLS} Spalten × ${ROWS} Zeilen; jedes Widget braucht type, x, y, w, h (x+w ≤ ${COLS}, y+h ≤ ${ROWS}, keine Überlappung) und optional options. Die Typen und ihre Optionen liefert streamdesk_pages mit widget_types=true. Danach mit streamdesk_goto hinspringen.`,
    inputSchema: {
      type: 'object',
      properties: {
        id: { type: 'string', description: `Seiten-ID, beginnt mit "${PAGE_PREFIX}", danach Kleinbuchstaben, Ziffern und Bindestriche (z. B. "${PAGE_PREFIX}turnier").` },
        title: { type: 'string', description: 'Titel der Seite (bis 60 Zeichen).' },
        icon: { type: 'string', description: 'Optional: ein Emoji für die Seite.' },
        widgets: {
          type: 'array', maxItems: 40,
          items: {
            type: 'object',
            properties: {
              type: { type: 'string' }, x: { type: 'integer' }, y: { type: 'integer' }, w: { type: 'integer' }, h: { type: 'integer' },
              options: { type: 'object' }, id: { type: 'string' },
            },
            required: ['type', 'x', 'y', 'w', 'h'],
          },
        },
      },
      required: ['id', 'title', 'widgets'],
    },
  },
];

async function show(a) {
  const title = str(a.title), body = str(a.body);
  if (!title && !body) return fail('Gib mindestens einen Titel oder einen Text an.');
  const items = Array.isArray(a.items) ? a.items.filter((x) => x && typeof x === 'object').map((x) => ({ label: str(x.label), value: str(x.value) })) : undefined;
  const r = await agentJson('POST', '/api/streamdesk/card', { body: { title, body, items, level: a.level || 'info', source: project() } });
  return text(`Karte „${title || body.slice(0, 40)}“ wird auf dem Fold angezeigt (id ${r.json?.id ?? '?'}).`);
}

async function ask(a, { signal, progress }) {
  const question = str(a.question);
  const options = Array.isArray(a.options) ? a.options.map(str) : [];
  if (!question) return fail('Gib eine Frage an.');
  if (options.length < 2 || options.length > 6) return fail('Gib 2 bis 6 Antworten an.');
  if (options.some((o) => !o)) return fail('Eine Antwort ist leer.');
  if (new Set(options).size !== options.length) return fail('Zwei Antworten sind gleich.');
  const timeout = Math.max(10, Math.min(900, Math.round(+a.timeout_sec || 180)));
  const created = await agentJson('POST', '/api/streamdesk/ask', {
    body: { question, options, detail: str(a.detail) || undefined, timeoutSec: timeout, project: project() },
  });
  const id = created.json?.id;
  if (!id) return fail('Der Agent hat keine Frage-ID zurückgegeben.');
  const phoneAway = created.json?.phoneConnected === false;
  const started = Date.now();
  const deadline = started + timeout * 1000 + 10_000; // the agent ends it at its time; a little slack for the clocks
  try {
    while (Date.now() < deadline) {
      if (signal.aborted) throw signal.reason ?? new Error('cancelled');
      const r = await agent('GET', `/api/streamdesk/ask/${encodeURIComponent(id)}?wait=50`, { timeoutMs: 65_000, signal });
      if (r.status === 404) return fail('Die Frage ist dem Agenten verloren gegangen (wurde er neu gestartet?).');
      if (!r.ok) throw new AgentError(agentFailure(r, '/api/streamdesk/ask'));
      const q = r.json || {};
      if (q.status === 'answered') return text(q.answer);
      if (q.status === 'cancelled') return text('Die Frage wurde abgebrochen, keine Antwort.');
      if (q.status === 'expired') break;
      progress?.(Math.round((Date.now() - started) / 1000), timeout, 'Warte auf eine Antwort auf dem Fold');
    }
  } catch (e) {
    if (signal.aborted) {
      // the call was cancelled in Claude Code: take the question off the Fold as well
      agent('DELETE', `/api/streamdesk/ask/${encodeURIComponent(id)}`).catch(() => {});
    }
    throw e;
  }
  return text(`Keine Antwort innerhalb von ${timeout} s.${phoneAway ? ' Das Fold war beim Fragen nicht verbunden (Bildschirm aus oder App im Hintergrund).' : ''}`);
}

async function notify(a) {
  const t = str(a.text);
  if (!t) return fail('Gib einen Text an.');
  await agentJson('POST', '/api/notify', { body: { text: t, title: str(a.title) || undefined } });
  return text('Hinweis an das Fold geschickt.');
}

/** A page by id, title (case and emoji ignored) or 1-based number. */
function findPage(pages, ref) {
  const want = str(ref);
  const plain = (s) => str(s).replace(/[\p{Extended_Pictographic}️]/gu, '').trim().toLowerCase();
  return pages.find((p) => p.id === want) || pages.find((p) => p.id?.toLowerCase() === want.toLowerCase())
    || pages.find((p) => plain(p.title) === plain(want))
    || (/^\d+$/.test(want) ? pages.filter((p) => p.enabled !== false)[+want - 1] : undefined);
}

async function gotoPage(a) {
  const ref = str(a.page);
  if (!ref) return fail('Gib eine Seite an.');
  const { settings } = await loadSettings();
  const page = findPage(settings.pages, ref);
  if (!page) return fail(`Keine Seite „${ref}“. Vorhanden: ${settings.pages.map((p) => `${p.id} (${p.title})`).join(', ')}.`);
  if (page.enabled === false) return fail(`Die Seite „${page.title}“ (${page.id}) ist ausgeschaltet und wird auf dem Fold nicht angezeigt.`);
  await agentJson('POST', `/api/goto/${encodeURIComponent(page.id)}?countdown=0`);
  return text(`Das Fold wechselt zur Seite „${page.title}“ (${page.id}).`);
}

async function listPages(a) {
  const { settings } = await loadSettings();
  const lines = settings.pages.map((p) => {
    const ws = Array.isArray(p.widgets) ? p.widgets : [];
    const types = [...new Set(ws.map((w) => w.type))].join(', ');
    return `- ${p.id}: ${p.icon ? p.icon + ' ' : ''}${p.title}${p.enabled === false ? ' (aus)' : ''}${p.id.startsWith(PAGE_PREFIX) ? ' [von Claude]' : ''} · ${ws.length} Widgets${types ? ` (${types})` : ''}`;
  });
  let out = `Seiten auf dem Fold (${settings.pages.length}):\n${lines.join('\n')}\n\nÄndern darfst du nur Seiten mit der ID „${PAGE_PREFIX}…“ (streamdesk_put_page).`;
  if (a.widget_types) {
    const cat = await widgetCatalog();
    const rows = [...cat.values()].map((w) => {
      const opts = Array.isArray(w.options) ? w.options.map((o) => `${o.key}${o.type ? ':' + o.type : ''}${o.default !== undefined && typeof o.default !== 'object' ? '=' + JSON.stringify(o.default) : ''}${Array.isArray(o.choices) ? ' [' + o.choices.map((c) => (Array.isArray(c) ? c[0] : c)).join('|') + ']' : ''}`).join(', ') : '';
      return `- ${w.type} (${w.name}${w.category ? ', ' + w.category : ''}) ${w.w ?? '?'}×${w.h ?? '?'}, min ${w.minW ?? 1}×${w.minH ?? 1}${opts ? ` · Optionen: ${opts}` : ''}`;
    });
    out += `\n\nWidget-Typen (${rows.length}), Größe als Breite×Höhe im ${COLS}×${ROWS}-Raster:\n${rows.join('\n')}`;
  }
  return text(out);
}

async function putPage(a) {
  const id = str(a.id);
  if (!new RegExp(`^${PAGE_PREFIX}[a-z0-9][a-z0-9-]{0,39}$`).test(id))
    return fail(`Die ID muss mit „${PAGE_PREFIX}“ beginnen, danach 1 bis 40 Kleinbuchstaben, Ziffern oder Bindestriche (z. B. „${PAGE_PREFIX}turnier“). Andere Seiten darf Claude nicht ändern.`);
  const title = str(a.title);
  if (!title || title.length > 60) return fail('Gib einen Titel mit 1 bis 60 Zeichen an.');
  if (!Array.isArray(a.widgets)) return fail('widgets muss eine Liste sein.');
  if (a.widgets.length > 40) return fail('Höchstens 40 Widgets pro Seite.');
  const cat = await widgetCatalog();
  if (!cat.size) return fail('Die Widget-Typen konnten nicht gelesen werden (weder vom Agenten noch aus widgets.json).');
  const grid = Array.from({ length: ROWS }, () => Array(COLS).fill(null));
  const used = new Set();
  const widgets = [];
  for (const [i, w] of a.widgets.entries()) {
    const where = `Widget ${i + 1}${w && w.type ? ` (${w.type})` : ''}`;
    if (!w || typeof w !== 'object') return fail(`${where}: kein Objekt.`);
    const def = cat.get(w.type);
    if (!def) return fail(`${where}: unbekannter Typ. Die Typen liefert streamdesk_pages mit widget_types=true.`);
    const [x, y, ww, hh] = [w.x, w.y, w.w, w.h].map(Number);
    if (![x, y, ww, hh].every(Number.isInteger)) return fail(`${where}: x, y, w und h müssen ganze Zahlen sein.`);
    if (x < 0 || y < 0 || ww < 1 || hh < 1 || x + ww > COLS || y + hh > ROWS)
      return fail(`${where}: liegt außerhalb des Rasters (${COLS} Spalten × ${ROWS} Zeilen; x+w ≤ ${COLS}, y+h ≤ ${ROWS}).`);
    for (let r = y; r < y + hh; r++) for (let c = x; c < x + ww; c++) {
      if (grid[r][c] !== null) return fail(`${where}: überlappt Widget ${grid[r][c] + 1} (Zelle x=${c}, y=${r}).`);
      grid[r][c] = i;
    }
    if (w.options !== undefined && (w.options === null || typeof w.options !== 'object' || Array.isArray(w.options)))
      return fail(`${where}: options muss ein Objekt sein.`);
    let wid = typeof w.id === 'string' && /^[A-Za-z0-9_-]{1,40}$/.test(w.id) ? w.id : `${w.type.replace(/[^A-Za-z0-9_-]/g, '')}-${i + 1}`;
    while (used.has(wid)) wid += '-x';
    used.add(wid);
    widgets.push({ id: wid, type: w.type, x, y, w: ww, h: hh, ...(w.options ? { options: w.options } : {}) });
  }
  // read, change one page, write back over exactly what was read (the agent refuses a save over a newer file: 409)
  for (let attempt = 0; attempt < 2; attempt++) {
    const { settings, version } = await loadSettings();
    const page = { id, title, icon: str(a.icon) || '✳️', enabled: true, widgets };
    const at = settings.pages.findIndex((p) => p.id === id);
    const replaced = at >= 0;
    if (replaced) settings.pages[at] = page; // the whole page: an old upright layout or background must not outlive its widgets
    else settings.pages.push(page);
    const r = await agent('PUT', '/api/settings', { body: settings, headers: version ? { 'X-Config-Version': version } : {} });
    if (r.status === 409 && attempt === 0) { log('settings changed meanwhile, trying again'); continue; }
    if (!r.ok) return fail(`Speichern abgelehnt: ${agentFailure(r, '/api/settings')}`);
    const phones = Array.isArray(settings.phones) ? settings.phones.filter((p) => Array.isArray(p.pages) && p.pages.length && !p.pages.includes(id)) : [];
    return text(`Seite „${title}“ (${id}) ${replaced ? 'ersetzt' : 'angelegt'}, ${widgets.length} Widgets. Mit streamdesk_goto {"page":"${id}"} springst du hin.`
      + (phones.length ? ` Hinweis: ${phones.map((p) => p.name || p.id).join(', ')} zeigt nur ausgewählte Seiten; dort muss die Seite in Einstellungen › Telefone ergänzt werden.` : ''));
  }
  return fail('Die Einstellungen wurden gleichzeitig woanders geändert. Versuch es noch einmal.');
}

const HANDLERS = { streamdesk_show: show, streamdesk_ask: ask, streamdesk_notify: notify, streamdesk_goto: gotoPage, streamdesk_pages: listPages, streamdesk_put_page: putPage };

// ---------------------------------------------------------------- JSON-RPC over stdio
const send = (msg) => process.stdout.write(JSON.stringify(msg) + '\n');
const reply = (id, result) => send({ jsonrpc: '2.0', id, result });
const replyError = (id, code, message) => send({ jsonrpc: '2.0', id, error: { code, message } });
const running = new Map(); // request id → AbortController, for notifications/cancelled

async function callTool(id, params) {
  const name = params?.name;
  const handler = HANDLERS[name];
  if (!handler) return replyError(id, -32602, `Unknown tool: ${name}`);
  const ctl = new AbortController();
  running.set(id, ctl);
  const token = params?._meta?.progressToken;
  const progress = token === undefined ? null
    : (done, total, message) => send({ jsonrpc: '2.0', method: 'notifications/progress', params: { progressToken: token, progress: done, total, message } });
  try {
    const result = await handler(params.arguments || {}, { signal: ctl.signal, progress });
    if (!ctl.signal.aborted) reply(id, result);
  } catch (e) {
    if (ctl.signal.aborted) return; // a cancelled request gets no answer
    if (!(e instanceof AgentError)) log(`${name} failed:`, e.stack || e.message);
    reply(id, fail(e instanceof AgentError ? e.message : `Fehler: ${e.message}`));
  } finally { running.delete(id); }
}

async function handle(msg) {
  if (!msg || typeof msg !== 'object' || msg.jsonrpc !== '2.0') return;
  const { id, method, params } = msg;
  const isRequest = id !== undefined && id !== null && typeof method === 'string';
  if (typeof method !== 'string') return; // a response to something we never asked
  if (!isRequest) {
    if (method === 'notifications/cancelled') running.get(params?.requestId)?.abort(new Error('cancelled'));
    return; // notifications/initialized and the rest need nothing
  }
  switch (method) {
    case 'initialize': {
      const asked = params?.protocolVersion;
      return reply(id, {
        protocolVersion: PROTOCOLS.includes(asked) ? asked : PROTOCOLS[0],
        capabilities: { tools: {} },
        serverInfo: SERVER,
        instructions: 'StreamDESK ist ein Galaxy Z Fold neben dem Mac des Nutzers. Zeig Ergebnisse dort mit streamdesk_show, frag kurze Entscheidungen mit streamdesk_ask, und bau eigene Seiten nur mit IDs "claude-…".',
      });
    }
    case 'ping': return reply(id, {});
    case 'tools/list': return reply(id, { tools: TOOLS });
    case 'tools/call': return callTool(id, params);
    default: return replyError(id, -32601, `Method not found: ${method}`);
  }
}

let buffer = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', (chunk) => {
  buffer += chunk;
  let nl;
  while ((nl = buffer.indexOf('\n')) >= 0) {
    const line = buffer.slice(0, nl).trim();
    buffer = buffer.slice(nl + 1);
    if (!line) continue;
    let msg;
    try { msg = JSON.parse(line); } catch (_) { send({ jsonrpc: '2.0', id: null, error: { code: -32700, message: 'Parse error' } }); continue; }
    for (const m of Array.isArray(msg) ? msg : [msg]) handle(m).catch((e) => log('handler crashed:', e.stack || e.message));
  }
});
process.stdin.on('end', () => process.exit(0));
log(`ready, agent ${BASE}`);
