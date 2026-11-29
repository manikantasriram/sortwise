// One place for everything that changes at launch. Set these as environment variables on the host
// (Cloudflare Pages / Vercel) or edit the fallbacks here.
const env = (k: string, fallback: string) => process.env[k] || fallback;

export const site = {
  name: 'Sortwise',
  url: env('NEXT_PUBLIC_SITE_URL', 'https://sortwiseapp.vercel.app'), // switch to the custom domain once it's bought
  tagline: 'The automatic file organizer for Windows',
  description:
    'Sortwise keeps Downloads, Desktop and Documents tidy on its own: it sorts new files into the right folders, renames messy names with DD-MM-YYYY dates and lets you undo anything. One-time price, works offline.',
  email: env('NEXT_PUBLIC_SUPPORT_EMAIL', 'sortwise.support@gmail.com'),
  version: '1.2.4',
  // Free 14-day trial installer (GitHub release asset; works while the repository is public)
  downloadUrl: env('NEXT_PUBLIC_DOWNLOAD_URL', 'https://github.com/manikantasriram/sortwise/releases/download/v1.2.4/Sortwise-win-Setup.exe'),
  // Dodo Payments checkout links for the two products
  buyBasic: env('NEXT_PUBLIC_BUY_BASIC', '#pricing'),
  buyPro: env('NEXT_PUBLIC_BUY_PRO', '#pricing'),
  prices: { basic: '12.99', pro: '24.99', currency: 'USD' },
  trialDays: 14,
  refundDays: 14,
  pcsPerKey: 2,
};
