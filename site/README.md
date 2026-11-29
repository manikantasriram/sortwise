# Sortwise website

The landing page at **https://sortwiseapp.vercel.app** (Next.js static export, Tailwind, light/dark, Vercel Web Analytics).

- **Deploys:** Vercel project `sortwiseapp` is connected to this repository with root directory `site/`.
  Every push to `main` that changes `site/` deploys to production automatically; other pushes are skipped.
- **Checks:** GitHub Actions (`.github/workflows/ci.yml`) builds the site on every push and pull request.
- **Launch settings** (`app/site.ts`, or set as Vercel environment variables):
  `NEXT_PUBLIC_SITE_URL`, `NEXT_PUBLIC_SUPPORT_EMAIL`, `NEXT_PUBLIC_DOWNLOAD_URL`, `NEXT_PUBLIC_BUY_BASIC`, `NEXT_PUBLIC_BUY_PRO`.
- **Explainer video:** made with Remotion in `../video` (`npm run render`), copied to `public/video/`.

```powershell
npm install
npm run dev     # http://localhost:3000
npm run build   # static site in out/
```
