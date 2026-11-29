// Sortwise licensing core. Shared by the Cloudflare Worker (production) and the
// Node dev server (local testing). Uses only WebCrypto, so it runs in both.
//
// How sharing is stopped:
//  - A key can be activated on at most `maxActivations` PCs (default 2).
//  - Activation returns a token signed with our private key (ECDSA P-256) that
//    names ONE machine id. The app verifies the signature with the embedded
//    public key and refuses a token minted for another PC.
//  - The app re-checks online every few days; a deactivated or refunded key
//    stops working once its token expires (45 days offline grace).

const TOKEN_DAYS = 45;
const DEFAULT_MAX_ACTIVATIONS = 2;
const CROCKFORD = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';
const enc = new TextEncoder();

export function b64url(bytes) {
  let s = '';
  for (const b of new Uint8Array(bytes)) s += String.fromCharCode(b);
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function newLicenseKey() {
  const bytes = crypto.getRandomValues(new Uint8Array(20));
  const chars = [...bytes].map((b) => CROCKFORD[b & 31]).join('');
  return `SW-${chars.slice(0, 5)}-${chars.slice(5, 10)}-${chars.slice(10, 15)}-${chars.slice(15, 20)}`;
}

export function normalizeKey(key) {
  return String(key || '').trim().toUpperCase().replace(/\s+/g, '');
}

export async function importPrivateKey(jwk) {
  return crypto.subtle.importKey('jwk', jwk, { name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign']);
}

async function signToken(privateKey, payload) {
  const body = b64url(enc.encode(JSON.stringify(payload)));
  const sig = await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, privateKey, enc.encode(body));
  return `${body}.${b64url(sig)}`;
}

function json(status, body) {
  return { status, body };
}

const isMachineId = (m) => typeof m === 'string' && /^[a-f0-9]{32,64}$/.test(m);

async function issue(env, lic, machineId) {
  const now = Math.floor(Date.now() / 1000);
  const token = await signToken(env.privateKey, {
    v: 1, k: lic.key, m: machineId, e: lic.email || '', t: lic.tier || 'pro', iat: now, exp: now + TOKEN_DAYS * 86400,
  });
  return json(200, { token, email: lic.email || '', tier: lic.tier || 'pro' });
}

async function loadActive(env, key) {
  const lic = await env.store.getLicense(normalizeKey(key));
  if (!lic) return [null, json(404, { error: 'invalid_key', message: 'That licence key does not exist.' })];
  if (lic.status !== 'active') return [null, json(403, { error: 'revoked', message: 'This licence key has been revoked.' })];
  return [lic, null];
}

export async function activate(env, body) {
  const { key, machineId, machineName = 'PC' } = body || {};
  if (!key || !isMachineId(machineId)) return json(400, { error: 'bad_request', message: 'Missing key or machine id.' });
  let [lic, err] = await loadActive(env, key);
  if (err && err.status === 404) err = await notYetRecorded(env, key);
  if (err) return err;

  const acts = await env.store.listActivations(lic.key);
  const existing = acts.find((a) => a.machineId === machineId);
  if (existing) {
    await env.store.touchActivation(lic.key, machineId);
    return issue(env, lic, machineId);
  }
  const max = lic.maxActivations || env.maxActivations || DEFAULT_MAX_ACTIVATIONS;
  if (acts.length >= max) {
    return json(409, {
      error: 'limit_reached',
      message: `This key is already active on ${acts.length} PC(s): ${acts.map((a) => a.machineName).join(', ')}. Deactivate it on one of them first.`,
    });
  }
  // The store adds the PC only while fewer than `max` are active, in one atomic step, so two activations
  // arriving at once can't both slip under the limit. No row added = no token.
  const added = await env.store.addActivation(lic.key, {
    machineId, machineName: String(machineName).slice(0, 60), activatedAt: new Date().toISOString(), lastSeen: new Date().toISOString(),
  }, max);
  if (!added) {
    const now = await env.store.listActivations(lic.key);
    if (now.some((a) => a.machineId === machineId)) return issue(env, lic, machineId); // same PC raced itself
    return json(409, { error: 'limit_reached', message: `This key is already active on ${now.length} PC(s). Deactivate it on one of them first.` });
  }
  return issue(env, lic, machineId);
}

// A key we have not recorded yet may be a fresh purchase whose webhook is still on its way (Dodo retries
// failed deliveries). Ask Dodo's public validate endpoint so the buyer gets "try again in a minute"
// instead of "invalid key". Returns the error reply to send.
async function notYetRecorded(env, key) {
  const invalid = json(404, { error: 'invalid_key', message: 'That licence key does not exist.' });
  if (!env.dodoBase) return invalid;
  try {
    const res = await (env.fetch || fetch)(`${env.dodoBase}/licenses/validate`, {
      method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ license_key: String(key).trim() }),
    });
    const out = res.ok ? await res.json() : null;
    if (out?.valid) return json(409, { error: 'processing', message: 'Your purchase is still being processed. Please try again in a minute.' });
  } catch { /* Dodo unreachable: fall through */ }
  return invalid;
}

export async function validate(env, body) {
  const { key, machineId } = body || {};
  if (!key || !isMachineId(machineId)) return json(400, { error: 'bad_request', message: 'Missing key or machine id.' });
  const [lic, err] = await loadActive(env, key);
  if (err) return err;
  const acts = await env.store.listActivations(lic.key);
  if (!acts.some((a) => a.machineId === machineId)) {
    return json(403, { error: 'not_activated', message: 'This PC is no longer activated for this key.' });
  }
  await env.store.touchActivation(lic.key, machineId);
  return issue(env, lic, machineId);
}

export async function deactivate(env, body) {
  const { key, machineId } = body || {};
  if (!key || !isMachineId(machineId)) return json(400, { error: 'bad_request', message: 'Missing key or machine id.' });
  await env.store.removeActivation(normalizeKey(key), machineId);
  return json(200, { ok: true });
}

export async function createLicense(env, { key, email = '', maxActivations, orderId = '', tier = 'pro' } = {}) {
  const lic = {
    key: key ? normalizeKey(key) : newLicenseKey(), email: String(email).slice(0, 200), status: 'active', tier: tier === 'basic' ? 'basic' : 'pro',
    maxActivations: Number(maxActivations) || env.maxActivations || DEFAULT_MAX_ACTIVATIONS,
    orderId: String(orderId), createdAt: new Date().toISOString(),
  };
  await env.store.createLicense(lic);
  return lic;
}

// Standard Webhooks signature check (used by Dodo Payments):
// signature = base64(HMAC-SHA256(secret, `${id}.${timestamp}.${body}`)), header "v1,<sig> v1,<sig2>"
export async function verifyWebhook(secret, headers, rawBody) {
  const id = headers['webhook-id'];
  const ts = headers['webhook-timestamp'];
  const sigHeader = headers['webhook-signature'];
  if (!id || !ts || !sigHeader || !secret) return false;
  if (Math.abs(Date.now() / 1000 - Number(ts)) > 300) return false;
  const raw = secret.startsWith('whsec_') ? secret.slice(6) : secret;
  const keyBytes = Uint8Array.from(atob(raw), (c) => c.charCodeAt(0));
  const key = await crypto.subtle.importKey('raw', keyBytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  const mac = await crypto.subtle.sign('HMAC', key, enc.encode(`${id}.${ts}.${rawBody}`));
  let expected = '';
  for (const b of new Uint8Array(mac)) expected += String.fromCharCode(b);
  expected = btoa(expected);
  return sigHeader.split(' ').some((part) => part.split(',')[1] === expected);
}

// Dodo Payments events (field names per docs.dodopayments.com, checked 2026-11-29).
// Dodo creates the licence key and emails it to the buyer; we record it with its tier so the app can activate it,
// and switch it off on refund or revocation. Activation limits and machine-bound tokens stay ours.
export async function dodoEvent(env, body) {
  const d = body?.data || {};
  switch (body?.type) {
    case 'license_key.created': {
      if (!d.key) return json(400, { error: 'bad_payload' });
      if (await env.store.getLicense(normalizeKey(d.key))) return json(200, { duplicate: true });
      const tier = env.basicProductId && d.product_id === env.basicProductId ? 'basic' : 'pro';
      await createLicense(env, { key: d.key, orderId: d.payment_id || '', tier, maxActivations: env.maxActivations });
      return json(200, { ok: true, tier });
    }
    case 'payment.succeeded': {
      // The key event has no email; fill it in from the payment so the app can show "Licensed to …".
      const email = d.customer?.email || '';
      if (email && d.payment_id && env.store.setEmailByOrder) await env.store.setEmailByOrder(d.payment_id, String(email).slice(0, 200));
      return json(200, { ok: true });
    }
    case 'entitlement_grant.revoked': {
      if (d.license_key?.key) await env.store.setStatus(normalizeKey(d.license_key.key), 'revoked');
      return json(200, { ok: true });
    }
    case 'refund.succeeded': {
      if (d.payment_id) await env.store.revokeByOrder(d.payment_id);
      return json(200, { ok: true });
    }
    default: return json(200, { ignored: body?.type || '' });
  }
}

// Router shared by both hosts. `req` = { method, path, headers (lower-case), rawBody }.
export async function route(env, req) {
  let body = {};
  try { body = req.rawBody ? JSON.parse(req.rawBody) : {}; } catch { return json(400, { error: 'bad_json' }); }

  if (req.method === 'GET' && req.path === '/health') return json(200, { ok: true });
  if (req.method !== 'POST') return json(404, { error: 'not_found' });

  switch (req.path) {
    case '/v1/activate': return activate(env, body);
    case '/v1/validate': return validate(env, body);
    case '/v1/deactivate': return deactivate(env, body);
    case '/v1/admin/licenses': {
      if (!env.adminToken || req.headers.authorization !== `Bearer ${env.adminToken}`) return json(401, { error: 'unauthorized' });
      const lic = await createLicense(env, body);
      return json(200, lic);
    }
    case '/v1/webhooks/dodo':
    case '/v1/webhooks/payment':
      if (!(await verifyWebhook(env.webhookSecret, req.headers, req.rawBody))) return json(401, { error: 'bad_signature' });
      return dodoEvent(env, body);
    default: return json(404, { error: 'not_found' });
  }
}
