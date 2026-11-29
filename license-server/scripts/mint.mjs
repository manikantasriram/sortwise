// Create a test licence key in the local dev database:
//   node scripts/mint.mjs you@example.com [maxActivations] [pro|basic]
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { newLicenseKey } from '../src/core.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const dbFile = path.join(root, 'data', 'dev-db.json');
let db = { licenses: {}, activations: {} };
try { db = JSON.parse(fs.readFileSync(dbFile, 'utf8')); } catch {}

const lic = {
  key: newLicenseKey(), email: process.argv[2] || 'test@example.com', status: 'active',
  tier: process.argv[4] === 'basic' ? 'basic' : 'pro',
  maxActivations: Number(process.argv[3]) || 2, orderId: 'dev', createdAt: new Date().toISOString(),
};
db.licenses[lic.key] = lic;
fs.mkdirSync(path.dirname(dbFile), { recursive: true });
fs.writeFileSync(dbFile, JSON.stringify(db, null, 2));
console.log(lic.key);
