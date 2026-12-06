# Orbital: EVE Layout Backup

Back up your EVE layout and exported overviews on your Windows PC. From the maker of [CaldariFW.com](https://caldarifw.com).

**[📥 Download Orbital.exe for Windows 📥](https://github.com/wintermute1337/eve-orbital-profile-backup/raw/233cb0b2ec28d200ebc61b296999a04be62c2adb/downloads/Orbital.exe)**

## Security checks

[![CodeQL source scan status](https://github.com/wintermute1337/eve-orbital-profile-backup/actions/workflows/codeql.yml/badge.svg?branch=main&event=push)](https://github.com/wintermute1337/eve-orbital-profile-backup/actions/workflows/codeql.yml)

GitHub CodeQL scans the C# application with its extended security queries when the app source or build changes, on pull requests, and weekly. Open a completed run to see the commit and reported finding count in the job summary. The badge shows whether the latest push scan completed successfully. This automated check covers source code; Windows SmartScreen separately evaluates the downloaded executable and its publisher.

The [first scan of the Windows preview source](https://github.com/wintermute1337/eve-orbital-profile-backup/actions/runs/47577673358) reported **0 findings**.

## Your first backup

Extract the preview ZIP, then open `out\Orbital.exe`. If you downloaded the standalone executable, open it directly.

1. Close EVE and open Orbital. If you have several launcher profiles, choose the one you want to save. Orbital shows how many layout files and exported overviews it found.
2. Click **Back up now**. Orbital saves a dated ZIP in your local Windows user folder. **Open backup folder** takes you directly to your copies.

## Preview a layout

**Availability:** The layout preview is in local testing. The current Windows download above is an earlier build.

Choose **Preview layout** for a launcher profile or **Preview ZIP...** for an existing backup. Select a character and a saved layout size to see where EVE remembers its windows. Click a window in the list to highlight it on the map.

- **Chat windows** appear in blue. **Show chat windows** turns them on or off in both the map and the list. “Chat stack 123 (2 tabs)” means two saved chat tabs share one window. The checkbox only changes the preview.
- **Neocom guide** marks the left edge of the screen. Move the illustrated sidebar to the right or turn it off to match how you play.
- **Layout size** uses EVE’s UI units. When the saved display settings match, Orbital also shows the resolution in pixels and the UI scale.

EVE remembers some closed windows, so the map can include windows that were open at different times. Overview-only backups have no window positions to draw. When you recognize the ZIP you want, **Continue to restore...** opens the restore confirmation.

## What does Orbital save?

Each ZIP combines two sources: the **one launcher profile you select** and the **overview exports already in this Windows user's Documents folder**. The file list in Orbital shows what will go into the backup.

| What you want to keep | What the backup contains |
| --- | --- |
| In-game window placement and UI layout | Orbital copies supported top-level `.dat`, `.ini`, `.yaml` and `.yml` files from the selected `settings_*` folder. These include character settings (`core_char_<ID>.dat`) and account settings (`core_user_<ID>.dat`) when present. If several pilots use that profile, their files travel together with their original IDs. Restoring creates a new launcher profile for use with those same accounts and characters. |
| Graphics preferences and resolution | Orbital copies profile YAML files, including `core_public_.yaml` when present, into the recovered profile before you launch EVE. They preserve the settings EVE wrote to those files. The restore preview tells you whether the ZIP contains `core_public_.yaml`. |
| Overview tabs, filters and presets | For a copy you can import later, **export your overview in EVE first**. Orbital picks up supported `.yaml`, `.yml` and `.xml` files in `Documents\EVE\Overview` across launcher profiles. Each export reflects the setup at the time you exported it. After changing your tabs, export again before backing up. |

**For the closest match to your original layout**, use the same game window size, resolution and in-game UI scale. On a different monitor, check those settings before manually moving windows. Orbital copies the saved files and leaves window positioning to EVE. Exact placement across different displays still needs in-game testing. Older Orbital ZIPs still restore, but cannot supply profile YAML that was never backed up. If you still have the original setup, make a fresh backup with the updated app.

**If Orbital shows “0 exported overviews,”** you can still back up your profile and its layout files. The ZIP will have no standalone overview to import. The position of your overview window is part of the UI layout; the tabs and filters displayed inside it are the overview configuration. CCP describes those settings as account-wide and says an export includes all configured tabs. [CCP's overview guide](https://support.eveonline.com/hc/en-us/articles/203273831-Overview-Settings)

## Restore a backup

Click **Restore backup**, choose your dated ZIP, review the destination, and confirm.

**To use a restored layout**, select your account in the EVE launcher and open its **Settings** tab. Under **Choose Profile**, select the `Recovered_…` profile named in Orbital’s confirmation, then launch EVE. Orbital creates this profile alongside your existing one. If the recovered name is missing from the list, try fully quitting and reopening the launcher, then check **Choose Profile** again.

![EVE launcher guide with arrow 1 pointing to Settings and arrow 2 pointing to the Choose Profile dropdown](assets/launcher-choose-profile.jpg)

*Launcher guide: the example shows Default. After restoring a layout, select the recovered profile named by Orbital.*

**To use restored overview exports**, import the files from inside EVE. Orbital puts them in `Documents\EVE\Overview` and saves a numbered copy if a filename is already taken. For an overview-only restore, skip the launcher step.

## Common questions

- **Which profile should I choose?** Choose the profile you use in the EVE launcher. Orbital lists Tranquility first when available. If two entries have the same profile name, use the installation path under the picker to tell them apart.
- **Why does Orbital show zero exported overviews?** It counts files you exported from EVE. To include a separate overview file, export it in EVE, close the client, and click **Refresh**. You can still back up the layout files shown.
- **Why is my profile missing?** Launch EVE with that profile on this Windows account, close the client, then click **Refresh**.

When only overview exports are found, Orbital can back those up on their own. Older single-source ZIPs can also be restored. Backups are ordinary, unencrypted ZIPs in `%LOCALAPPDATA%\Orbital\Backups`.

Orbital uses Windows Forms on 64-bit Windows with .NET Framework 4.8 and runs as the current user. In-game verification of recovered profiles is pending.
## Inspect and build

Application logic is in `Orbital.cs`. Run these commands in PowerShell from the project directory on 64-bit Windows with .NET Framework 4.8 installed.

```powershell
.\build.ps1
.\test.ps1
.\out\Orbital.exe
```

The build invokes the Windows .NET Framework compiler. Tests use temporary synthetic files for both supported snapshot types.

## Verify a GitHub release

The included workflow builds and tests source on Windows. Pushing a version tag beginning with `v` to a public GitHub repository triggers a release with the executable, its SHA-256 checksum and a GitHub build provenance attestation. To verify a published binary, use the repository name shown below.

```powershell
gh attestation verify .\Orbital.exe --repo wintermute1337/eve-orbital-profile-backup
Get-FileHash .\Orbital.exe -Algorithm SHA256
```

The attestation identifies the repository and workflow that produced the downloaded file. Compare the printed hash with the release's SHA256SUMS.txt. The executable has no Windows Authenticode publisher signature.

## License

Orbital's code is distributed under the [MIT License](LICENSE). You can read the license in the app under **About → MIT License**.

Orbital is an independent fan project. EVE Online is a trademark of CCP hf. CCP marks are excluded from Orbital's MIT license.

