# Sortwise — files that file themselves

Smart file organizer for Windows. Watches folders (Downloads, Desktop, anything), gives files readable
names and moves them into the right place the moment they finish downloading. One-time price, 14-day trial.

**Requirements:** Windows 10 (version 1607 or later) or Windows 11, 64-bit. The installer is self-contained, so nothing else needs installing.

## What's in here

| Path | What |
|---|---|
| `src/Sortwise` | The app — C# .NET 10, WPF + WPF-UI (Fluent / Mica), tray icon, Velopack installer |
| `license-server` | Licence activation server — Cloudflare Worker + D1 (live) and a Node dev server (testing) |
| `tests` | Engine tests (`Sortwise.Tests`) and the UI walkthrough (`ui-walkthrough.ps1`) |
| `releases/Sortwise-win-Setup.exe` | The installer (per-user, no admin, auto-update ready) |
| `tools/make-icon.ps1` | Regenerates `Assets/app.ico` |

## Features

- **Smart rename**: app name + version for installers, artist + title for music, the title inside PDFs/Office files, the name hidden in the download link, photo date taken, or `type_site_date` as a last resort. Dates are always DD-MM-YYYY. `IMG_4821.jpg` becomes `photo_01-04-2024_125216.jpg`, `8f3a9c1e44.pdf` becomes `quarterly-report-q3-2026.pdf`. Names that are already meaningful are kept exactly as they are.
- **You choose what changes** per folder: sort and rename, only sort (keep names) or only rename (keep files in place).
- **Rules**: conditions (type, extension, name, size, age, *downloaded from* site) with all/any matching; actions (smart rename, rename with placeholders, move, copy, unzip, Recycle Bin). First matching rule wins.
- **8 one-click recipes**: sort by type, screenshots by month, photos by date taken, invoices, unzip, old-installer clean-up, big videos, tidy Desktop.
- **Safe by design**: waits until downloads finish, never overwrites files (adds -2), sends duplicates and deletions to the Recycle Bin, and leaves files that existed before a folder was added alone unless you choose *Preview & organize*.
- **Preview before organizing**, **full activity history with per-file Undo** and **Undo last batch**.
- Dashboard stats, tray menu (pause/resume, organize now), batched notifications, start with Windows, light/dark theme, export/import rules.
- **Organize my whole PC**: one click sets sensible rules for Downloads, Desktop, Documents, Pictures, Videos and Music (OneDrive-aware).
- **Dashboard**: animated Tidiness Score with one-click fixes, disk-space ring with your biggest folders, 14-day activity chart, count-up stats.
- **Licensing**: 14-day trial (everything unlocked), then a key that activates on 2 PCs. The server signs a token bound to the PC's id, so a shared key or a copied file stops working on a third PC. Two tiers: **Sortwise** ($12.99, sorting) and **Sortwise Pro** ($24.99). Keys are sold and emailed by Dodo Payments; refunds switch the key off automatically.

### Pro tools
- **Duplicate Finder** — exact copies (size → edge hash → SHA-256) and look-alike photos (perceptual hash); keep newest/oldest/shortest path; removals go to the Recycle Bin.
- **Storage Cleaner** — large files, old installers, forgotten downloads, temp files, Recycle Bin, plus Windows temp files, Windows Update leftovers, crash dumps and the thumbnail cache (one permission prompt); permanent deletions are clearly marked.
- **Bulk Renamer** — pattern, `{n:000}` numbering, find/replace (regex), case; live preview, clash detection, undo.
- **Image Tools** — convert between JPG, PNG, WebP, GIF, BMP and TIFF, resize, quality, strips GPS/camera data, honours rotation.
- **PDF Tools** — merge PDFs, or combine scans and photos into one PDF in the order you choose.
- **Drop Shelf** — floating always-on-top tray, `Ctrl + Alt + D`, drag in/out, move/copy all.
- **Explorer right-click menu** — Tidy with Sortwise, Find duplicates, Bulk rename, Convert or resize, Add to Drop Shelf (Windows 11: under "Show more options"). Selections arrive as one batch via a named pipe.

## Tests

```powershell
cd license-server; node src/dev-server.mjs  # keep running: the tests use this local licence server, never the live one
dotnet run --project tests/Sortwise.Tests   # engine tests in a sandbox (sorting, renaming, undo, tools, cleaner, licensing)
pwsh tests/ui-walkthrough.ps1               # clicks every page, button and dialog of an isolated copy (leave the PC idle)
node license-server/scripts/selftest.mjs    # licence server: Dodo webhooks, refunds, 2-PC limit, real D1 SQL
```

To run an isolated copy of the app with its own settings (it never touches startup, hotkeys or the Explorer menu): set `SORTWISE_HOME` to an empty folder before launching.

## Test it locally

```powershell
# 1. licence server (keep this window open)
cd license-server; node src/dev-server.mjs
# 2. in another window: make a test key
cd license-server; node scripts/mint.mjs you@example.com
# 3. point the app at the local server, then Sortwise > Licence > paste the key > Activate
$env:SORTWISE_LICENSE_SERVER = 'http://127.0.0.1:8787'
```

Rebuild the installer after code changes:

```powershell
cd src/Sortwise; dotnet publish -c Release -o ../../publish
cd ../..; vpk pack --packId Sortwise --packVersion 1.2.4 --packDir publish --mainExe Sortwise.exe --packTitle Sortwise --icon src/Sortwise/Assets/app.ico --outputDir releases
```

## Microsoft Store

`pwsh tools/make-msix.ps1 -Version 1.2.4.0` builds the Store package (MSIX). The Store signs it, so Store installs show no
SmartScreen warning. Submission steps and the differences of the Store version: [docs/microsoft-store.md](docs/microsoft-store.md).

## Before you sell it (go-live checklist)

1. **Name check** — search trademarks and buy the domain (sortwise.app or similar). Rename everywhere if taken.
2. **Payments (Dodo Payments)** — create two one-time products, *Sortwise Basic* ($12.99) and *Sortwise Pro* ($24.99), with **licence keys enabled**. Dodo is the merchant of record: it handles tax, emails the key to the buyer and pays out to India.
3. **Licence server** — already live on Cloudflare (`DefaultServer` in `src/Sortwise/Licensing/LicenseManager.cs`). To connect Dodo:
   ```powershell
   cd license-server
   npx wrangler secret put WEBHOOK_SECRET   # paste the signing secret from Dodo's webhook settings
   # wrangler.toml: BASIC_PRODUCT_ID = "<Dodo id of Sortwise Basic>", DODO_MODE = "live" when you go live
   npx wrangler deploy
   ```
   In Dodo, add a webhook to `https://<worker>/v1/webhooks/dodo` for `license_key.created`, `payment.succeeded`, `refund.succeeded` and `entitlement_grant.revoked`. Redeploying from scratch: `wrangler d1 create sortwise-licenses` (id into `wrangler.toml`), `wrangler d1 execute sortwise-licenses --remote --file schema.sql`, then `wrangler secret put` for `LICENSE_PRIVATE_JWK`, `ADMIN_TOKEN` and `WEBHOOK_SECRET`, and `wrangler deploy`.
4. **Point the app at the shop** — set `BuyUrl` in `src/Sortwise/Licensing/LicenseManager.cs` and `UpdateFeed` in `UI/Pages/SettingsPage.xaml.cs`.
5. **Code-sign the installer** (Azure Trusted Signing ≈ $10/month, or an OV certificate) or SmartScreen will warn buyers. Velopack signs via `vpk pack --azureTrustedSignFile …` or `--signParams …`.
6. Landing page with a 30-second demo GIF, then launch on Reddit, Product Hunt and YouTube.

**Never commit or share `license-server/keys/private.jwk`.** Anyone with it can mint keys. Back it up somewhere safe; if it's lost, every existing key stops validating.

Honest limits: any desktop app can be cracked by a determined person (.NET is easy to decompile; an obfuscator raises the bar). The licence stops casual sharing, which is where nearly all lost sales come from.

## Licence

The source code is released under the [MIT License](LICENSE). Third-party components and their licences are listed in `src/Sortwise/Assets/THIRD-PARTY-NOTICES.txt`.
