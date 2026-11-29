import type { NextConfig } from 'next';

// Static export: plain HTML/CSS with a tiny bit of JS, served from any CDN (Cloudflare Pages / Vercel) for free.
const nextConfig: NextConfig = {
  output: 'export',
  trailingSlash: true,
  images: { unoptimized: true }, // screenshots are pre-optimised to WebP by scripts/shots.mjs
  poweredByHeader: false,
};

export default nextConfig;
