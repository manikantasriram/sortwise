// Local licence server for testing: node src/dev-server.mjs  (listens on http://127.0.0.1:8787)
// Same API as the production Cloudflare Worker, but stores data in data/dev-db.json.
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { route, importPrivateKey } from './core.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const dbFile = path.join(root, 'data', 'dev-db.json');
const jwkFile = path.join(root, 'keys', 'private.jwk');

if (!fs.existsSync(jwkFile)) {
  console.error('No signing key yet. Run: node scripts/keygen.mjs');
  process.exit(1);
}

export function loadDb() {
  try { return JSON.parse(fs.readFileSync(dbFile, 'utf8')); } catch { return { licenses: {}, activations: {} }; }
}
export function saveDb(db) {
  fs.mkdirSync(path.dirname(dbFile), { recursive: true });
  fs.writeFileSync(dbFile, JSON.stringify(db, null, 2));
}

const store = {
  async getLicense(key) { return loadDb().licenses[key] || null; },
  async createLicense(lic) { const db = loadDb(); db.licenses[lic.key] = lic; saveDb(db); },
  async findByOrder(orderId) { return Object.values(loadDb().licenses).find((l) => l.orderId === orderId) || null; },
  async listActivations(key) { return loadDb().activations[key] || []; },
  async addActivation(key, a) { const db = loadDb(); (db.activations[key] ||= []).push(a); saveDb(db); },
  async touchActivation(key, machineId) {
    const db = loadDb(); const a = (db.activations[key] || []).find((x) => x.machineId === machineId);
    if (a) { a.lastSeen = new Date().toISOString(); saveDb(db); }
  },
  async removeActivation(key, machineId) {
    const db = loadDb(); db.activations[key] = (db.activations[key] || []).filter((x) => x.machineId !== machineId); saveDb(db);
  },
};

const env = {
  store,
  privateKey: await importPrivateKey(JSON.parse(fs.readFileSync(jwkFile, 'utf8'))),
  adminToken: process.env.ADMIN_TOKEN || 'dev-admin-token',
  webhookSecret: process.env.WEBHOOK_SECRET || '',
  maxActivations: 2,
};

http.createServer((req, res) => {
  let raw = '';
  req.on('data', (c) => { raw += c; if (raw.length > 1e5) req.destroy(); });
  req.on('end', async () => {
    const headers = Object.fromEntries(Object.entries(req.headers).map(([k, v]) => [k.toLowerCase(), String(v)]));
    const out = await route(env, { method: req.method, path: new URL(req.url, 'http://x').pathname, headers, rawBody: raw })
      .catch((e) => ({ status: 500, body: { error: 'server_error', message: e.message } }));
    console.log(`${new Date().toISOString()}  ${req.method} ${req.url} -> ${out.status}${out.body.error ? ' ' + out.body.error : ''}`);
    res.writeHead(out.status, { 'content-type': 'application/json' });
    res.end(JSON.stringify(out.body));
  });
}).listen(8787, '127.0.0.1', () => console.log('Sortwise dev licence server on http://127.0.0.1:8787'));
