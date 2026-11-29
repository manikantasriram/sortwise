# Sortwise — files that file themselves

Smart file organizer for Windows. Watches folders (Downloads, Desktop, anything), gives files readable
names and moves them into the right place the moment they finish downloading. One-time price, 14-day trial.

## What's in here

| Path | What |
|---|---|
| `src/Sortwise` | The app — C# .NET 10, WPF + WPF-UI (Fluent / Mica), tray icon, Velopack installer |
| `license-server` | Licence activation server — Cloudflare Worker + D1 (prod) and a Node dev server (testing) |
| `releases/Sortwise-win-Setup.exe` | The installer (per-user, no admin, auto-update ready) |
| `tools/make-icon.ps1` | Regenerates `Assets/app.ico` |

## Features

- **Smart rename**: app name + version for installers, artist + title for music, the title inside PDFs/Office files, the name hidden in the download link, photo date taken, or `type_site_date` as a last resort. `IMG_4821.jpg` becomes `photo_2024-04-01_125216.jpg`, `8f3a9c1e44.pdf` becomes `quarterly-report-q3-2026.pdf`.
- **Rules**: conditions (type, extension, name, size, age, *downloaded from* site) with all/any matching; actions (smart rename, rename with placeholders, move, copy, unzip, Recycle Bin). First matching rule wins.
- **8 one-click recipes**: sort by type, screenshots by month, photos by date taken, invoices, unzip, old-installer clean-up, big videos, tidy Desktop.
- **Safe by design**: waits until downloads finish, never overwrites files (adds -2), sends duplicates and deletions to the Recycle Bin, and leaves files that existed before a folder was added alone unless you choose *Preview & organize*.
- **Preview before organizing**, **full activity history with per-file Undo** and **Undo last batch**.
- Dashboard stats, tray menu (pause/resume, organize now), batched notifications, start with Windows, light/dark theme, export/import rules.
- **Organize my whole PC**: one click sets sensible rules for Downloads, Desktop, Documents, Pictures, Videos and Music (OneDrive-aware).
- **Dashboard**: animated Tidiness Score with one-click fixes, disk-space ring with your biggest folders, 14-day activity chart, count-up stats.
- **Licensing**: 14-day trial (everything unlocked), then a key that activates on 2 PCs. The server signs a token bound to the PC's id, so a shared key or a copied file stops working on a third PC. Two tiers: **Sortwise** ($12.99, sorting) and **Sortwise Pro** ($24.99).

### Pro tools
- **Duplicate Finder** — exact copies (size → edge hash → SHA-256) and look-alike photos (perceptual hash); keep newest/oldest/shortest path; removals go to the Recycle Bin.
- **Storage Cleaner** — large files, old installers, forgotten downloads, temp files, Recycle Bin; permanent deletions are clearly marked.
- **Bulk Renamer** — pattern, `{n:000}` numbering, find/replace (regex), case; live preview, clash detection, undo.
- **Image Tools** — HEIC/WebP/PNG/… → JPG or PNG, resize, quality, strips GPS/camera data, honours rotation.
- **Drop Shelf** — floating always-on-top tray, `Ctrl + Alt + D`, drag in/out, move/copy all.
- **Explorer right-click menu** — Tidy with Sortwise, Find duplicates, Bulk rename, Convert or resize, Add to Drop Shelf (Windows 11: under "Show more options"). Selections arrive as one batch via a named pipe.

## Tests

```powershell
dotnet run --project tests/Sortwise.Tests   # engine tests in a temp sandbox (duplicates, rename+undo, images, cleaner scan)
```

To run an isolated copy of the app with its own settings (it never touches startup, hotkeys or the Explorer menu): set `SORTWISE_HOME` to an empty folder before launching.

## Test it locally

```powershell
# 1. licence server (keep this window open)
cd license-server; node src/dev-server.mjs
# 2. in another window: make a test key
cd license-server; node scripts/mint.mjs you@example.com
# 3. Sortwise > Licence > paste the key > Activate
```

Rebuild the installer after code changes:

```powershell
cd src/Sortwise; dotnet publish -c Release -o ../../publish
cd ../..; vpk pack --packId Sortwise --packVersion 1.0.1 --packDir publish --mainExe Sortwise.exe --packTitle Sortwise --icon src/Sortwise/Assets/app.ico --outputDir releases
```

## Before you sell it (go-live checklist)

1. **Name check** — search trademarks and buy the domain (sortwise.app or similar). Rename everywhere if taken.
2. **Payments** — create a Dodo Payments (or Lemon Squeezy/Paddle) product at your price. They are the merchant of record, so they handle tax and pay out to India.
3. **Deploy the licence server**:
   ```powershell
   cd license-server
   npx wrangler d1 create sortwise-licenses          # paste the id into wrangler.toml
   npx wrangler d1 execute sortwise-licenses --remote --file schema.sql
   Get-Content keys/private.jwk | npx wrangler secret put LICENSE_PRIVATE_JWK
   npx wrangler secret put ADMIN_TOKEN
   npx wrangler secret put WEBHOOK_SECRET             # from the payment provider's webhook settings
   npx wrangler secret put RESEND_API_KEY             # optional: emails the key to the buyer
   npx wrangler secret put BASIC_PRODUCT_ID           # payment product id of the $12.99 tier; every other product = Pro
   npx wrangler deploy
   ```
   Point the provider's `payment.succeeded` webhook at `https://<worker>/v1/webhooks/payment` (check field names against their docs). Mark refunded keys `revoked` in D1.
4. **Point the app at it** — set `DefaultServer` and `BuyUrl` in `src/Sortwise/Licensing/LicenseManager.cs`, and `UpdateFeed` in `UI/Pages/SettingsPage.xaml.cs`.
5. **Code-sign the installer** (Azure Trusted Signing ≈ $10/month, or an OV certificate) or SmartScreen will warn buyers. Velopack signs via `vpk pack --azureTrustedSignFile …` or `--signParams …`.
6. Landing page with a 30-second demo GIF, then launch on Reddit, Product Hunt and YouTube.

**Never commit or share `license-server/keys/private.jwk`.** Anyone with it can mint keys. Back it up somewhere safe; if it's lost, every existing key stops validating.

Honest limits: any desktop app can be cracked by a determined person (.NET is easy to decompile; an obfuscator raises the bar). The licence stops casual sharing, which is where nearly all lost sales come from.
