import Link from 'next/link';
import { Logo } from './Logo';
import ThemeToggle from './ThemeToggle';
import { site } from '../site';

export function Header() {
  return (
    <header className="sticky top-0 z-40 border-b border-line bg-bg/75 backdrop-blur-xl">
      <nav className="mx-auto flex h-16 max-w-6xl items-center justify-between px-5" aria-label="Main">
        <Link href="/" aria-label="Sortwise home"><Logo /></Link>
        <div className="hidden items-center gap-8 text-sm text-muted md:flex">
          <a href="/#features" className="transition hover:text-ink">Features</a>
          <a href="/#pro" className="transition hover:text-ink">Pro tools</a>
          <a href="/#pricing" className="transition hover:text-ink">Pricing</a>
          <a href="/#faq" className="transition hover:text-ink">FAQ</a>
        </div>
        <div className="flex items-center gap-2.5">
          <ThemeToggle />
          <a href="/#download" className="btn btn-primary hidden !h-10 sm:inline-flex">Download free</a>
        </div>
      </nav>
    </header>
  );
}

export function Footer() {
  return (
    <footer className="border-t border-line">
      <div className="mx-auto flex max-w-6xl flex-col gap-6 px-5 py-10 text-sm text-muted md:flex-row md:items-center md:justify-between">
        <div className="flex items-center gap-3">
          <Logo />
          <span>© {new Date().getFullYear()} Sortwise</span>
        </div>
        <div className="flex flex-wrap gap-x-6 gap-y-2">
          <Link href="/privacy/" className="hover:text-ink">Privacy</Link>
          <Link href="/terms/" className="hover:text-ink">Terms</Link>
          <Link href="/refund/" className="hover:text-ink">Refunds</Link>
          <a href={`mailto:${site.email}`} className="hover:text-ink">{site.email}</a>
        </div>
      </div>
    </footer>
  );
}

/** Shared layout for the legal pages. */
export function LegalPage({ title, updated, children }: { title: string; updated: string; children: React.ReactNode }) {
  return (
    <>
      <Header />
      <main className="mx-auto max-w-3xl px-5 py-16">
        <h1 className="text-4xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-2 text-sm text-muted">Last updated {updated}</p>
        <div className="mt-10 space-y-5 leading-relaxed text-muted [&_h2]:mt-10 [&_h2]:text-lg [&_h2]:font-semibold [&_h2]:text-ink [&_a]:text-accent [&_a]:underline [&_ul]:list-disc [&_ul]:space-y-2 [&_ul]:pl-5">
          {children}
        </div>
      </main>
      <Footer />
    </>
  );
}
