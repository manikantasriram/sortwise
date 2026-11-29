// Production licence server on Cloudflare Workers + D1.
// Deploy: see ../README.md. Secrets: LICENSE_PRIVATE_JWK, ADMIN_TOKEN, WEBHOOK_SECRET, RESEND_API_KEY (optional).
import { route, importPrivateKey } from './core.js';

let cachedKey;

function d1Store(db) {
  return {
    async getLicense(key) { return db.prepare('SELECT * FROM licenses WHERE key = ?').bind(key).first(); },
    async findByOrder(orderId) { return db.prepare('SELECT * FROM licenses WHERE order_id = ?').bind(orderId).first(); },
    async createLicense(l) {
      await db.prepare('INSERT INTO licenses (key, email, status, tier, max_activations, order_id, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)')
        .bind(l.key, l.email, l.status, l.tier, l.maxActivations, l.orderId, l.createdAt).run();
    },
    async listActivations(key) {
      const { results } = await db.prepare('SELECT machine_id AS machineId, machine_name AS machineName, activated_at AS activatedAt, last_seen AS lastSeen FROM activations WHERE key = ?').bind(key).all();
      return results;
    },
    async addActivation(key, a) {
      await db.prepare('INSERT INTO activations (key, machine_id, machine_name, activated_at, last_seen) VALUES (?, ?, ?, ?, ?)')
        .bind(key, a.machineId, a.machineName, a.activatedAt, a.lastSeen).run();
    },
    async touchActivation(key, machineId) {
      await db.prepare('UPDATE activations SET last_seen = ? WHERE key = ? AND machine_id = ?').bind(new Date().toISOString(), key, machineId).run();
    },
    async removeActivation(key, machineId) {
      await db.prepare('DELETE FROM activations WHERE key = ? AND machine_id = ?').bind(key, machineId).run();
    },
  };
}

// D1 returns snake_case columns; map licence rows to the camelCase shape core.js expects.
function wrapLicenseRows(store) {
  const map = (r) => r && { key: r.key, email: r.email, status: r.status, tier: r.tier || 'pro', maxActivations: r.max_activations, orderId: r.order_id, createdAt: r.created_at };
  return { ...store, getLicense: async (k) => map(await store.getLicense(k)), findByOrder: async (o) => map(await store.findByOrder(o)) };
}

async function sendKeyEmail(apiKey, from, lic) {
  if (!apiKey || !lic.email) return;
  await fetch('https://api.resend.com/emails', {
    method: 'POST',
    headers: { authorization: `Bearer ${apiKey}`, 'content-type': 'application/json' },
    body: JSON.stringify({
      from, to: lic.email, subject: 'Your Sortwise licence key',
      text: `Thanks for buying Sortwise!\n\nYour licence key: ${lic.key}\n\nOpen Sortwise > Licence, paste the key and press Activate. It works on ${lic.maxActivations} PCs; deactivate an old PC to move it.\n`,
    }),
  });
}

export default {
  async fetch(request, env) {
    cachedKey ||= await importPrivateKey(JSON.parse(env.LICENSE_PRIVATE_JWK));
    const headers = {};
    for (const [k, v] of request.headers) headers[k.toLowerCase()] = v;
    const out = await route({
      store: wrapLicenseRows(d1Store(env.DB)),
      privateKey: cachedKey,
      adminToken: env.ADMIN_TOKEN,
      webhookSecret: env.WEBHOOK_SECRET,
      basicProductId: env.BASIC_PRODUCT_ID || '',
      maxActivations: Number(env.MAX_ACTIVATIONS) || 2,
      sendKeyEmail: (lic) => sendKeyEmail(env.RESEND_API_KEY, env.EMAIL_FROM || 'Sortwise <licences@sortwise.app>', lic),
    }, { method: request.method, path: new URL(request.url).pathname, headers, rawBody: await request.text() });
    return new Response(JSON.stringify(out.body), { status: out.status, headers: { 'content-type': 'application/json' } });
  },
};
