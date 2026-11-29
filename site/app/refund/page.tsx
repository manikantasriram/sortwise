import type { Metadata } from 'next';
import { LegalPage } from '../components/Chrome';
import { site } from '../site';

export const metadata: Metadata = { title: 'Refund policy', alternates: { canonical: '/refund/' } };

export default function Refund() {
  return (
    <LegalPage title="Refund policy" updated="29 November 2026">
      <p>We want you to be happy with Sortwise. That&apos;s why every feature can be tried free for {site.trialDays} days before you pay.</p>
      <h2>{site.refundDays}-day money-back guarantee</h2>
      <p>If Sortwise isn&apos;t right for you, ask for a full refund within {site.refundDays} days of purchase. No questions asked.</p>
      <h2>How to request one</h2>
      <p>Email <a href={`mailto:${site.email}`}>{site.email}</a> with your order email or licence key. Refunds are issued by Dodo Payments to your original payment method, usually within 5 to 10 business days.</p>
      <h2>After a refund</h2>
      <p>The licence key is switched off and the app returns to trial mode. Your files and settings are not affected.</p>
    </LegalPage>
  );
}
