#!/usr/bin/env node
// Test for streamdesk-mcp.mjs without a live agent: starts a tiny fake agent on a random port, spawns the MCP server
// against it and talks MCP over stdio (initialize, tools/list, tools/call). Run: node mcp/test-mcp.mjs
import { spawn } from 'node:child_process';
import http from 'node:http';
import assert from 'node:assert/strict';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));

// ---------------------------------------------------------------- fake agent
const seen = [];          // every request: { method, path, headers, body }
let settings = {
  display: { language: 'de' },
  phones: [],
  pages: [
    { id: 'home', title: 'Home', icon: '🏠', enabled: true, widgets: [{ id: 'clock', type: 'clock', x: 0, y: 0, w: 6, h: 4 }] },
    { id: 'music', title: '🎵 Musik', icon: '🎵', enabled: true, widgets: [] },
    { id: 'claude-alt', title: 'Alt', icon: '✳️', enabled: true, upright: true, widgets: [{ id: 'n', type: 'note', x: 0, y: 0, w: 3, h: 2 }] },
  ],
  steam: { apiKey: 'secret-stays' },
};
let version = 1000;
let polls = 0;

const fake = http.createServer((req, res) => {
  let body = '';
  req.on('data', (c) => { body += c; });
  req.on('end', () => {
    const u = new URL(req.url, 'http://x');
    const entry = { method: req.method, path: u.pathname, query: u.searchParams, headers: req.headers, body: body ? JSON.parse(body) : null };
    seen.push(entry);
    const json = (status, data, headers = {}) => { res.writeHead(status, { 'Content-Type': 'application/json', ...headers }); res.end(JSON.stringify(data)); };
    const key = `${req.method} ${u.pathname}`;
    if (key === 'POST /api/streamdesk/card') return json(200, { id: 'card1', ...entry.body });
    if (key === 'POST /api/streamdesk/ask') {
      if (entry.body.question === 'old agent') return json(404, {});
      return json(200, { id: 'q1', expiresAt: Date.now() + 60_000, now: Date.now(), phoneConnected: true });
    }
    if (key === 'GET /api/streamdesk/ask/q1') {
      polls++;
      return json(200, polls < 2 ? { id: 'q1', status: 'pending' } : { id: 'q1', status: 'answered', answer: 'Variante B' });
    }
    if (key === 'POST /api/notify') return json(200, { seq: 1 });
    if (req.method === 'POST' && u.pathname.startsWith('/api/goto/')) return json(200, { seq: 2 });
    if (key === 'GET /api/settings') return json(200, settings, { 'X-Config-Version': String(version) });
    if (key === 'PUT /api/settings') {
      if (req.headers['x-config-version'] !== String(version)) return json(409, { error: 'conflict' });
      settings = entry.body;
      version++;
      return json(200, { version: String(version) });
    }
    if (key === 'GET /api/catalog') return json(200, { cols: 12, rows: 6, widgets: [{ type: 'clock', name: 'Clock', w: 6, h: 4 }] });
    json(404, { error: 'not here' });
  });
});
await new Promise((r) => fake.listen(0, '127.0.0.1', r));
const url = `http://127.0.0.1:${fake.address().port}`;

// ---------------------------------------------------------------- MCP client
const child = spawn(process.execPath, [join(here, 'streamdesk-mcp.mjs')], { env: { ...process.env, STREAMDESK_URL: url }, stdio: ['pipe', 'pipe', 'pipe'] });
let stderr = '';
child.stderr.on('data', (c) => { stderr += c; });
const waiting = new Map();
const notes = [];
let out = '';
child.stdout.setEncoding('utf8');
child.stdout.on('data', (c) => {
  out += c;
  let nl;
  while ((nl = out.indexOf('\n')) >= 0) {
    const line = out.slice(0, nl);
    out = out.slice(nl + 1);
    const msg = JSON.parse(line); // stdout must carry nothing but protocol messages
    if (msg.id !== undefined && waiting.has(msg.id)) { waiting.get(msg.id)(msg); waiting.delete(msg.id); } else notes.push(msg);
  }
});
let nextId = 1;
const rpc = (method, params) => new Promise((resolve, reject) => {
  const id = nextId++;
  const timer = setTimeout(() => reject(new Error(`no answer to ${method}`)), 10_000);
  waiting.set(id, (m) => { clearTimeout(timer); resolve(m); });
  child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n');
});
const call = async (name, args, meta) => (await rpc('tools/call', { name, arguments: args, ...(meta ? { _meta: meta } : {}) })).result;
const textOf = (r) => r.content.map((c) => c.text).join('\n');

let passed = 0;
async function test(name, fn) {
  try { await fn(); passed++; console.log(`ok   ${name}`); }
  catch (e) { console.log(`FAIL ${name}\n${e.stack}\n--- server stderr ---\n${stderr}`); process.exitCode = 1; }
}

await test('initialize answers with the client\'s protocol version', async () => {
  const r = await rpc('initialize', { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'test', version: '0' } });
  assert.equal(r.result.protocolVersion, '2025-03-26');
  assert.deepEqual(r.result.capabilities, { tools: {} });
  assert.equal(r.result.serverInfo.name, 'streamdesk');
  child.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');
});

await test('an unknown protocol version gets the latest', async () => {
  const r = await rpc('initialize', { protocolVersion: '1999-01-01', capabilities: {} });
  assert.equal(r.result.protocolVersion, '2025-06-18');
});

await test('ping and unknown methods', async () => {
  assert.deepEqual((await rpc('ping')).result, {});
  assert.equal((await rpc('resources/list')).error.code, -32601);
});

await test('tools/list has the six tools with schemas', async () => {
  const { tools } = (await rpc('tools/list')).result;
  assert.deepEqual(tools.map((t) => t.name).sort(),
    ['streamdesk_ask', 'streamdesk_goto', 'streamdesk_notify', 'streamdesk_pages', 'streamdesk_put_page', 'streamdesk_show']);
  for (const t of tools) { assert.equal(t.inputSchema.type, 'object'); assert.ok(t.description.length > 20); }
});

await test('streamdesk_show posts a card with the Fetch Metadata headers', async () => {
  const r = await call('streamdesk_show', { title: 'Tests grün', body: '- 42/42\n- **fertig**', items: [{ label: 'Dauer', value: '12 s' }], level: 'ok' });
  assert.ok(!r.isError, textOf(r));
  assert.match(textOf(r), /card1/);
  const req = seen.find((s) => s.path === '/api/streamdesk/card');
  assert.equal(req.body.title, 'Tests grün');
  assert.equal(req.body.level, 'ok');
  assert.deepEqual(req.body.items, [{ label: 'Dauer', value: '12 s' }]);
  assert.equal(req.headers['sec-fetch-site'], 'same-origin');
  assert.equal(req.headers['sec-fetch-mode'], 'cors');
  assert.equal(req.headers['sec-fetch-dest'], 'empty');
  assert.equal(req.headers.origin, undefined);
});

await test('streamdesk_ask long-polls until the answer and returns its text', async () => {
  const r = await call('streamdesk_ask', { question: 'A oder B?', options: ['Variante A', 'Variante B'], timeout_sec: 60 }, { progressToken: 'p1' });
  assert.ok(!r.isError, textOf(r));
  assert.equal(textOf(r), 'Variante B');
  const created = seen.find((s) => s.path === '/api/streamdesk/ask');
  assert.deepEqual(created.body.options, ['Variante A', 'Variante B']);
  assert.equal(created.body.timeoutSec, 60);
  assert.equal(seen.filter((s) => s.path === '/api/streamdesk/ask/q1').at(-1).query.get('wait'), '50');
  assert.ok(notes.some((n) => n.method === 'notifications/progress' && n.params.progressToken === 'p1'));
});

await test('streamdesk_ask checks its options before asking', async () => {
  const r = await call('streamdesk_ask', { question: 'Q', options: ['nur eine'] });
  assert.equal(r.isError, true);
  const d = await call('streamdesk_ask', { question: 'Q', options: ['A', 'A'] });
  assert.equal(d.isError, true);
});

await test('an agent without the endpoints is told apart', async () => {
  const r = await call('streamdesk_ask', { question: 'old agent', options: ['A', 'B'] });
  assert.equal(r.isError, true);
  assert.match(textOf(r), /streamdesk-agent\.sh/);
});

await test('streamdesk_notify and streamdesk_goto (by title, at once)', async () => {
  assert.ok(!(await call('streamdesk_notify', { text: 'Build fertig', title: 'CI' })).isError);
  assert.equal(seen.find((s) => s.path === '/api/notify').body.text, 'Build fertig');
  const r = await call('streamdesk_goto', { page: 'Musik' });
  assert.ok(!r.isError, textOf(r));
  const go = seen.find((s) => s.path.startsWith('/api/goto/'));
  assert.equal(go.path, '/api/goto/music');
  assert.equal(go.query.get('countdown'), '0');
  assert.equal((await call('streamdesk_goto', { page: 'gibt es nicht' })).isError, true);
});

await test('streamdesk_pages lists the pages and, on request, the widget types', async () => {
  const r = await call('streamdesk_pages', { widget_types: true });
  assert.match(textOf(r), /home: 🏠 Home/);
  assert.match(textOf(r), /claude-alt: .*\[von Claude\]/);
  assert.match(textOf(r), /- claude-cards /); // from widgets.json in the repo
});

await test('streamdesk_put_page never touches other pages', async () => {
  const before = seen.filter((s) => s.method === 'PUT').length;
  assert.equal((await call('streamdesk_put_page', { id: 'home', title: 'X', widgets: [] })).isError, true);
  assert.equal((await call('streamdesk_put_page', { id: 'claude-x', title: 'X', widgets: [{ type: 'nope', x: 0, y: 0, w: 1, h: 1 }] })).isError, true);
  assert.equal((await call('streamdesk_put_page', { id: 'claude-x', title: 'X', widgets: [{ type: 'clock', x: 8, y: 0, w: 6, h: 4 }] })).isError, true);
  assert.equal((await call('streamdesk_put_page', { id: 'claude-x', title: 'X', widgets: [
    { type: 'clock', x: 0, y: 0, w: 6, h: 4 }, { type: 'note', x: 5, y: 0, w: 3, h: 2 }] })).isError, true);
  assert.equal(seen.filter((s) => s.method === 'PUT').length, before, 'refused pages must not be saved');
});

await test('streamdesk_put_page adds and replaces claude- pages over the version it read', async () => {
  const pagesBefore = JSON.parse(JSON.stringify(settings.pages));
  const r = await call('streamdesk_put_page', { id: 'claude-turnier', title: 'Turnier', icon: '🏐', widgets: [
    { type: 'clock', x: 0, y: 0, w: 6, h: 4 }, { type: 'note', x: 6, y: 0, w: 6, h: 6, options: { text: 'Samstag 10 Uhr' } }] });
  assert.ok(!r.isError, textOf(r));
  assert.match(textOf(r), /angelegt/);
  const put = seen.filter((s) => s.method === 'PUT').at(-1);
  assert.equal(put.headers['x-config-version'], '1000');
  assert.deepEqual(settings.pages.slice(0, 3), pagesBefore, 'the other pages are byte for byte the same');
  assert.equal(settings.steam.apiKey, 'secret-stays');
  const page = settings.pages.find((p) => p.id === 'claude-turnier');
  assert.equal(page.title, 'Turnier');
  assert.equal(page.widgets.length, 2);
  assert.deepEqual(page.widgets[1].options, { text: 'Samstag 10 Uhr' });
  assert.equal(new Set(page.widgets.map((w) => w.id)).size, 2);

  const again = await call('streamdesk_put_page', { id: 'claude-alt', title: 'Neu', widgets: [] });
  assert.match(textOf(again), /ersetzt/);
  const alt = settings.pages.find((p) => p.id === 'claude-alt');
  assert.equal(alt.title, 'Neu');
  assert.equal(alt.upright, undefined);
  assert.equal(settings.pages.length, 4);
});

child.stdin.end();
fake.close();
console.log(`${passed} passed${process.exitCode ? ', some failed' : ''}`);
