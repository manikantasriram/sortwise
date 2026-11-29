# Publishing Sortwise on the Microsoft Store

The Store signs the app for you, so buyers who install from the Store never see the blue
"Windows protected your PC" screen. The website installer stays as it is.

## What is already done

- `tools/make-msix.ps1` builds the Store package (MSIX) with icons, tiles and the manifest.
- The app detects when it runs from the Store package and follows Store rules automatically:

| Feature | Website installer | Store version |
|---|---|---|
| Start with Windows | Switch in Settings | "Startup apps" button opens Windows Settings (Store rule 10.2.8: user consent) |
| Explorer right-click menu | Optional | Hidden (packaged apps can't register it this way) |
| Windows temp, Update leftovers, Delivery cache clean-up | Yes, one permission prompt | Hidden (Store apps may not ask for administrator rights) |
| Everything else (sorting, renaming, Pro tools, licence) | Yes | Yes |
| Updates | Installer | Microsoft Store |

- Tested: the package was installed on a real PC, the Store-mode settings, cleaner and licence were checked, then removed. Engine tests cover the Store clean-up rules.

## Your steps

1. **Create the developer account (free):** go to <https://storedeveloper.microsoft.com>, sign in with a personal
   Microsoft account and choose **Individual**. Verify with a government ID and a selfie on your phone.
   Whether India is eligible isn't listed on Microsoft's pages, so you'll find out at sign-up.
2. **Reserve the name:** done. *Sortwise* was taken, so the reserved name is **Sortwise File Organizer**
   (Store ID `9NTMMRTXMGNF`, <https://apps.microsoft.com/detail/9NTMMRTXMGNF>). Submit before the reservation's 3 months run out.
3. **Identity values** (Partner Center › Product identity):
   `ManikantaSriram.SortwiseFileOrganizer`, `CN=5DBA0858-90C3-4B8C-92B0-2DF8A69ACCD0`, `Manikanta Sriram`.
4. **Build the package:** easiest on GitHub: *Actions › Store package › Run workflow*, then download `sortwise-msix`
   from the run. Or on your PC:
   ```powershell
   pwsh tools/make-msix.ps1 -Version 1.2.4.0 -IdentityName "ManikantaSriram.SortwiseFileOrganizer" -Publisher "CN=5DBA0858-90C3-4B8C-92B0-2DF8A69ACCD0" -PublisherDisplayName "Manikanta Sriram" -DisplayName "Sortwise File Organizer"
   ```
   The file appears in `releases/store/`. The last part of the version must stay `0`; raise the first three for each update.
   The package's display name must match the reserved name, or certification rejects it.
5. **Fill in the submission:**
   - **Pricing:** a **paid** listing. Base price **$12.99** buys Sortwise; **Sortwise Pro** is a durable add-on with product
     id **`sortwise_pro`** (that exact id: the app looks for it) priced so the two together come to about $24.99. Turn on the
     Store **free trial** so people can try before buying. The Store version takes no licence keys: it reads the Store
     licence, unlocks Pro when the add-on is owned, and its Buy buttons open the Store purchase dialog
     (`Licensing/StoreLicensing.cs`). Microsoft keeps its commission on Store sales. The website keeps selling keys.
   - **Category:** Utilities & tools. **Privacy policy URL:** the website's `/privacy/` page (required for desktop apps, policy 10.5.1).
   - **Restricted capability `runFullTrust`:** justification: *"Sortwise is a desktop (WPF) file organizer that watches,
     moves and renames files in folders the user chooses."*
   - **Screenshots:** the app screenshots in `site/public/shots/` (1600 px wide) work. Add at least four.
   - **Description, features and search terms:** reuse the website copy.
   - **Age rating:** complete the questionnaire. There's no user-generated content or chat.
6. **Submit.** Microsoft runs its certification tests (a few hours to a few days). Fix anything it reports, rebuild with a
   higher version number and resubmit.

## Known limitations of the Store version

- When the user turns on *Start with Windows* in Windows Settings, Sortwise opens its window at sign-in instead of
  starting quietly in the tray. Detecting a startup launch needs the Windows Runtime activation API, a later improvement.
- The Explorer right-click menu and Windows-level clean-ups are website-installer features.
