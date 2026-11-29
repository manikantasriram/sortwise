import type { Metadata } from 'next';
import { LegalPage } from '../components/Chrome';
import { site } from '../site';

export const metadata: Metadata = { title: 'Terms of use', alternates: { canonical: '/terms/' } };

export default function Terms() {
  return (
    <LegalPage title="Terms of use" updated="29 November 2026">
      <p>By downloading or using Sortwise you agree to these terms.</p>
      <h2>Your licence</h2>
      <ul>
        <li>A licence is a one-time purchase for personal or business use on up to {site.pcsPerKey} PCs at a time. You can move it by deactivating an old PC.</li>
        <li>It includes all 1.x updates. Licences are personal and may not be resold, shared or published.</li>
        <li>The free trial lasts {site.trialDays} days and includes every feature.</li>
      </ul>
      <h2>Purchases</h2>
      <p>Our order process is conducted by our online reseller Dodo Payments, who is the merchant of record for all orders. Dodo Payments handles payment, billing, taxes and related customer service enquiries.</p>
      <h2>Using Sortwise responsibly</h2>
      <p>Sortwise moves, renames and deletes files when you ask it to. It skips system folders, offers previews and undo, and sends deleted files to the Recycle Bin where Windows allows. Some clean-ups (such as Windows temporary files) are permanent, and the app says so before running them. Please keep backups of important data.</p>
      <h2>Warranty and liability</h2>
      <p>Sortwise is provided &quot;as is&quot;. To the extent allowed by law, we are not liable for data loss or indirect damages arising from its use. Our total liability is limited to the amount you paid for the licence.</p>
      <h2>Contact</h2>
      <p>Questions? Email <a href={`mailto:${site.email}`}>{site.email}</a>.</p>
    </LegalPage>
  );
}
