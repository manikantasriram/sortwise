// Creates the licence signing key pair ONCE.
//   keys/private.jwk  -> secret. Never commit or ship it. Upload to Cloudflare with:
//                        npx wrangler secret put LICENSE_PRIVATE_JWK < keys/private.jwk
//   keys/public.txt   -> goes into the app (src/Sortwise/Licensing/LicenseConfig.cs)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const dir = path.join(root, 'keys');
if (fs.existsSync(path.join(dir, 'private.jwk')) && !process.argv.includes('--force')) {
  console.error('keys/private.jwk already exists. Re-running would invalidate every licence. Use --force only if you mean it.');
  process.exit(1);
}
const pair = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, true, ['sign', 'verify']);
const jwk = await crypto.subtle.exportKey('jwk', pair.privateKey);
const spki = Buffer.from(await crypto.subtle.exportKey('spki', pair.publicKey)).toString('base64');
fs.mkdirSync(dir, { recursive: true });
fs.writeFileSync(path.join(dir, 'private.jwk'), JSON.stringify(jwk));
fs.writeFileSync(path.join(dir, 'public.txt'), spki);
console.log('Public key (paste into LicenseConfig.cs):\n' + spki);
