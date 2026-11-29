import type { Metadata, Viewport } from 'next';
import { Inter } from 'next/font/google';
import { site } from './site';
import RevealObserver from './components/RevealObserver';
import { Analytics } from '@vercel/analytics/next';
import './globals.css';

// Self-hosted at build time (no request to Google from visitors), swapped in without layout shift.
const inter = Inter({ subsets: ['latin'], display: 'swap', variable: '--font-inter' });

const title = 'Sortwise: Automatic File Organizer for Windows';

export const metadata: Metadata = {
  metadataBase: new URL(site.url),
  title: { default: title, template: '%s · Sortwise' },
  description: site.description,
  applicationName: site.name,
  keywords: ['file organizer for windows', 'organize downloads folder', 'automatic file sorter', 'rename files windows',
    'duplicate file finder', 'declutter pc', 'desktop organizer', 'bulk rename'],
  alternates: { canonical: '/' },
  openGraph: { type: 'website', url: '/', siteName: site.name, title, description: site.description, locale: 'en_US' },
  twitter: { card: 'summary_large_image', title, description: site.description },
  robots: { index: true, follow: true, googleBot: { index: true, follow: true, 'max-image-preview': 'large' } },
  category: 'technology',
};

export const viewport: Viewport = {
  themeColor: [
    { media: '(prefers-color-scheme: light)', color: '#fbfbfd' },
    { media: '(prefers-color-scheme: dark)', color: '#0b0d12' },
  ],
  colorScheme: 'light dark',
};

// Runs before first paint: saved choice, else the system setting. Also flags that JS is on (for scroll reveals).
const themeScript = `(function(){try{var d=document.documentElement;d.classList.add('js');var t=localStorage.getItem('theme');if(t!=='light'&&t!=='dark'){t=matchMedia('(prefers-color-scheme: dark)').matches?'dark':'light'}d.setAttribute('data-theme',t)}catch(e){}})()`;

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" data-theme="light" className={inter.variable} suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: themeScript }} />
      </head>
      <body className="font-sans">
        {children}
        <RevealObserver />
        {/* Vercel Web Analytics: cookieless visitor counts, pages and countries */}
        <Analytics />
      </body>
    </html>
  );
}
