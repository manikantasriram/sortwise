// Licence server self-test: node scripts/selftest.mjs
// Runs the production router and the REAL D1 SQL (worker.js) against Node's built-in SQLite, with signed
// Dodo Payments webhooks. No network, no Cloudflare account needed. Exit code 1 if anything fails.
import { DatabaseSync } from 'node:sqlite';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { route } from '../src/core.js';
import { d1Store, wrapLicenseRows } from '../src/worker.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
let pass = 0, fail = 0;
const check = (ok, what) => { ok ? pass++ : fail++; console.log(`${ok ? 'PASS' : 'FAIL'}  ${what}`); };

// D1-shaped wrapper over node:sqlite, so worker.js's SQL runs unchanged.
const sqlite = new DatabaseSync(':memory:');
sqlite.exec(fs.readFileSync(path.join(root, 'schema.sql'), 'utf8'));
const d1 = {
  prepare(sql) {
    const st = sqlite.prepare(sql);
    return {
      bind: (...a) => ({
        first: async () => st.get(...a) ?? null,
        all: async () => ({ results: st.all(...a) }),
        run: async () => ({ meta: { changes: Number(st.run(...a).changes) } }),
      }),
    };
  },
};

const { privateKey } = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, true, ['sign', 'verify']);
const secretBytes = crypto.getRandomValues(new Uint8Array(24));
const webhookSecret = 'whsec_' + Buffer.from(secretBytes).toString('base64');
let fakeDodo = { valid: false };
const env = {
  store: wrapLicenseRows(d1Store(d1)), privateKey, adminToken: 'admin-test', webhookSecret,
  basicProductId: 'pdt_basic', maxActivations: 2, dodoBase: 'https://dodo.test',
  fetch: async () => ({ ok: true, json: async () => fakeDodo }),
};

const post = (p, body, headers = {}) => route(env, { method: 'POST', path: p, headers, rawBody: JSON.stringify(body) });
async function webhook(type, data, { tamper = false, ts } = {}) {
  const raw = JSON.stringify({ business_id: 'bus_x', type, timestamp: new Date().toISOString(), data });
  const id = 'msg_' + Math.random().toString(36).slice(2);
  const t = String(ts ?? Math.floor(Date.now() / 1000));
  const key = await crypto.subtle.importKey('raw', secretBytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  const sig = Buffer.from(await crypto.subtle.sign('HMAC', key, new TextEncoder().encode(`${id}.${t}.${raw}`))).toString('base64');
  return route(env, {
    method: 'POST', path: '/v1/webhooks/dodo', rawBody: tamper ? raw.replace('pdt_', 'pdX_') : raw,
    headers: { 'webhook-id': id, 'webhook-timestamp': t, 'webhook-signature': `v1,${sig}` },
  });
}
const m = (n) => n.toString(16).padStart(2, '0').repeat(32); // 64-hex machine ids
const tierOf = (token) => JSON.parse(Buffer.from(token.split('.')[0], 'base64url').toString()).t;

// ---- webhook authenticity
check((await webhook('license_key.created', { key: 'PRO-AAAA-BBBB', product_id: 'pdt_pro' }, { tamper: true })).status === 401, 'tampered webhook rejected');
check((await webhook('license_key.created', { key: 'PRO-AAAA-BBBB', product_id: 'pdt_pro' }, { ts: Math.floor(Date.now() / 1000) - 3600 })).status === 401, 'replayed (old) webhook rejected');
check((await post('/v1/webhooks/dodo', { type: 'license_key.created', data: { key: 'X' } })).status === 401, 'unsigned webhook rejected');

// ---- Dodo key arrives -> activates with the right tier
const pro = await webhook('license_key.created', { id: 'lic_1', key: 'pro-aaaa-bbbb-cccc', product_id: 'pdt_pro', payment_id: 'pay_1' });
check(pro.status === 200 && pro.body.tier === 'pro', 'license_key.created records a Pro key');
check((await webhook('license_key.created', { id: 'lic_1', key: 'pro-aaaa-bbbb-cccc', product_id: 'pdt_pro', payment_id: 'pay_1' })).body.duplicate === true, 'repeated delivery is ignored (no duplicate)');
const basic = await webhook('license_key.created', { id: 'lic_2', key: 'BAS-1111-2222', product_id: 'pdt_basic', payment_id: 'pay_2' });
check(basic.body.tier === 'basic', 'Basic product id gives a basic key');

let r = await post('/v1/activate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(1), machineName: 'Laptop' });
check(r.status === 200 && tierOf(r.body.token) === 'pro', 'Dodo key activates (case-insensitive) and the token says Pro');
r = await post('/v1/activate', { key: 'BAS-1111-2222', machineId: m(1) });
check(r.status === 200 && tierOf(r.body.token) === 'basic', 'basic key token says basic');

await webhook('payment.succeeded', { payment_id: 'pay_1', customer: { email: 'buyer@example.com' } });
r = await post('/v1/validate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(1) });
check(r.status === 200 && r.body.email === 'buyer@example.com', 'payment.succeeded fills in the buyer email');

// ---- 2-PC limit, including simultaneous activations (atomic SQL)
r = await post('/v1/activate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(2) });
check(r.status === 200, 'second PC activates');
r = await post('/v1/activate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(3) });
check(r.status === 409 && r.body.error === 'limit_reached', 'third PC is refused');
r = await post('/v1/activate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(1) });
check(r.status === 200, 'an already-activated PC can re-activate');

await webhook('license_key.created', { key: 'RACE-KEY-0001', product_id: 'pdt_pro', payment_id: 'pay_3' });
const burst = await Promise.all([4, 5, 6, 7, 8].map((n) => post('/v1/activate', { key: 'RACE-KEY-0001', machineId: m(n) })));
const ok = burst.filter((x) => x.status === 200).length;
const rows = sqlite.prepare("SELECT COUNT(*) AS n FROM activations WHERE key = 'RACE-KEY-0001'").get().n;
check(ok === 2 && rows === 2, `5 simultaneous activations: exactly 2 succeed (got ${ok}, rows ${rows})`);
const same = await Promise.all([1, 2, 3].map(() => post('/v1/activate', { key: 'BAS-1111-2222', machineId: m(9) })));
check(same.every((x) => x.status === 200), 'the same PC activating 3 times at once is not counted as 3 PCs');

// ---- refunds and revocation
await webhook('refund.succeeded', { payment_id: 'pay_1', refund_id: 'ref_1' });
r = await post('/v1/validate', { key: 'PRO-AAAA-BBBB-CCCC', machineId: m(1) });
check(r.status === 403 && r.body.error === 'revoked', 'refund revokes the key');
await webhook('entitlement_grant.revoked', { license_key: { key: 'bas-1111-2222' } });
r = await post('/v1/activate', { key: 'BAS-1111-2222', machineId: m(1) });
check(r.status === 403, 'revoked entitlement switches the key off');

// ---- unknown keys
fakeDodo = { valid: true };
r = await post('/v1/activate', { key: 'JUST-BOUGHT-123', machineId: m(1) });
check(r.status === 409 && r.body.error === 'processing', 'fresh purchase before the webhook: "still processing", not "invalid"');
fakeDodo = { valid: false };
r = await post('/v1/activate', { key: 'MADE-UP-KEY-1', machineId: m(1) });
check(r.status === 404 && r.body.error === 'invalid_key', 'made-up key is rejected');
check((await webhook('subscription.active', {})).body.ignored === 'subscription.active', 'unrelated events are ignored');

// ---- admin-minted keys still work (giveaways, reviewers)
r = await post('/v1/admin/licenses', { tier: 'pro', email: 'reviewer@example.com' }, { authorization: 'Bearer admin-test' });
check(r.status === 200 && r.body.key.startsWith('SW-'), 'admin can mint a key');
check((await post('/v1/admin/licenses', {}, { authorization: 'Bearer wrong' })).status === 401, 'admin endpoint needs the token');

console.log(`\n${pass} passed, ${fail} failed`);
process.exit(fail ? 1 : 0);
