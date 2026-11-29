import type { Metadata } from 'next';
import { LegalPage } from '../components/Chrome';
import { site } from '../site';

export const metadata: Metadata = { title: 'Privacy policy', alternates: { canonical: '/privacy/' } };

export default function Privacy() {
  return (
    <LegalPage title="Privacy policy" updated="30 November 2026">
      <p>Sortwise is built to keep your files on your PC. This page explains the little data that does leave it.</p>
      <h2>Your files</h2>
      <p>Sortwise sorts, renames and cleans files entirely on your computer. File names, contents and folder structures are never uploaded, collected or shared.</p>
      <h2>Licence checks</h2>
      <p>To activate and occasionally re-check a licence, the app sends our licence server your licence key, an anonymous PC identifier (a one-way hash, not your name or hardware serials) and your PC&apos;s name, so you can tell your activated PCs apart. This is stored to enforce the {site.pcsPerKey}-PC limit and is deleted on request.</p>
      <h2>Purchases</h2>
      <p>Payments are handled by Dodo Payments, our merchant of record. They receive your name, email, billing details and payment information under their own privacy policy. We receive your email and order details so we can deliver and support your licence. We never see your full card number.</p>
      <h2>This website</h2>
      <p>The site uses Vercel Web Analytics to count visits. It sets no cookies and doesn&apos;t identify you: it records the page you viewed, the referring site, your browser, device type and country, in aggregate. Your light or dark mode choice is saved in your own browser.</p>
      <h2>Your rights</h2>
      <p>You can ask for a copy of your data, or for it to be deleted, at any time by emailing <a href={`mailto:${site.email}`}>{site.email}</a>.</p>
    </LegalPage>
  );
}
