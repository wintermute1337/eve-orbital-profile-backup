# Orbital: EVE Layout Backup

Back up your EVE layout and exported overviews on your Windows PC. From the maker of [CaldariFW.com](https://caldarifw.com).

**[📥 Download Orbital.exe for Windows 📥](https://github.com/wintermute1337/eve-orbital-profile-backup/raw/e047a9f9b7300ae21543bb191f4bb1b8400df10d/downloads/Orbital.exe)**

## Your first backup

Extract the preview ZIP, then open `out\Orbital.exe`. If you downloaded the standalone executable, open it directly.

1. Close EVE and open Orbital. If you have several launcher profiles, choose the one you want to save. Orbital shows how many layout files and exported overviews it found.
2. Click **Back up now**. Orbital saves a dated ZIP in your local Windows user folder. **Open backup folder** takes you directly to your copies.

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

Each manual backup includes the selected profile’s supported DAT and INI files and the available YAML, YML and XML exports from Documents\EVE\Overview. Export your overview in EVE if you want a standalone overview file. When only overview exports are found, Orbital can back those up on their own. Older single-source ZIPs can also be restored. Backups are ordinary, unencrypted ZIPs in %LOCALAPPDATA%\Orbital\Backups.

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

