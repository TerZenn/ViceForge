<p align="center"><img src="ViceForge.png" width="112" alt="Vice Forge Launcher logo"></p>
<h1 align="center">Vice Forge Launcher</h1>
<p align="center">Manage GTA VI mods, runners and saves from one Windows app.</p>
<p align="center"><a href="https://github.com/TerZenn/ViceForge/releases/latest/download/Vice.Forge.Launcher.exe"><strong>Download for Windows x64</strong></a> · <a href="Guide.md">User guide</a> · <a href="https://github.com/TerZenn/ViceForge/issues">Report a bug</a></p>

Created by **TerZenn** and **ChatGPT (OpenAI)**. TerZenn designed the launcher, guided feature development and tested real-world setups with community testers. ChatGPT wrote most of the code and helped debug and test it.

## Download and run

1. Open [Releases](https://github.com/TerZenn/ViceForge/releases) and choose **Vice.Forge.Launcher.exe** under **Assets** on the latest release. The source archives are for developers.
2. Save the EXE in its own folder and double-click it. The standalone build includes .NET 10. There is no setup wizard or separate runtime to install to open the app.
3. Use **Find launchers** to search selected drives or **Add unlisted runner** under Launcher Profiles to register an EXE directly. Select a profile and choose **Set as default**.
4. If you want to reuse saves, choose **Save source** before installing a runner. Back up your saves first. Then open **Discover Mods** or **Runners**.

The download contains the manager only. You supply the game files. Runners are the programs that launch the game. Each runner can have its own hardware requirements, mods, hooks and save locations.

## Update Vice Forge Launcher

**Using public 1.0?** Close it and replace the EXE once with the [latest Windows build](https://github.com/TerZenn/ViceForge/releases/latest/download/Vice.Forge.Launcher.exe). Version 1.0 predates the updater.

Starting with 1.0.1, Vice Forge checks for newer stable versions on startup. Choose **Download & restart** to update in place or **Later** to keep working. For a manual check, click the version beside the logo and choose **Check for updates**. No GitHub account is required.

The launcher verifies the publisher signature, file size, SHA-256 and product version. Keep the EXE in a writable folder with room for both copies. The previous version stays beside it as a `.bak` file. See [update recovery](Guide.md#launcher-updates) for details.

## Optional components

| If you want to… | What you need |
| --- | --- |
| View mod pages and VirusTotal reports inside the app | [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download) if missing. Choose the Evergreen runtime. |
| Open .7z archives | [7-Zip for Windows](https://www.7-zip.org/download.html) in Program Files. ZIP files work out of the box. |
| Run a publisher's .sh installer | [Git for Windows](https://git-scm.com/install/windows) with Git Bash in Program Files. Use a Windows installer when available. |
| Use mods that depend on script hooks | Check the mod author's requirements. Some need [VISE](https://github.com/letilav0/VISE/releases), [ViceHook](https://github.com/0x000NULL/vicehook/releases) or another hook installed separately. |

Internet access is needed for live catalogs, downloads, update checks and reports. You can manage local files without creating an account.

## What you can do

### Discover and install mods

- Browse [Portwatch](https://portwatch-vi.xyz/mods/) and [aVIary](https://aviary.at/) together. Matching projects share a card. Read descriptions, view covers and open the original listing in the app.
- Search by name, site or category. Sort by newest, most popular, most downloaded, recently updated or name. Return to the same spot after installing.
- Review compatibility warnings without hiding mods for other runners. Choose a release, including supported prereleases, and review its destination before writing files.
- Download from supported sources including GitHub and GitLab, or drag in ZIP, 7z, ASI and DLL files. Review multiple imports, preview nested ZIPs, skip source archives and combine numbered packs.
- Install plugins, scripts, textures and VISE packages in runner-specific folders. If the layout is unclear, choose files and a destination manually. Review bundled installers separately, choose which to run and control their prompts.

### Manage your library

- Detect existing mods, link them to their sources and use **Compare ZIPs** to match associated files without reinstalling. Review uncertain matches manually. View a multi-part mod as one entry or inspect its components.
- Enable or disable mods, open their folder, review associated files and setup history, and move mods to Trash. Review optional config cleanup and restore tracked files when needed. Shared or uncertain files are protected from automatic cleanup.
- Check installed versions and updates at startup. Use **Update selected** or **Update all**. Mark a mod as working locally to remember compatibility for that profile. Eligible updates can proceed together. Unverified results, higher detection counts and external installers can require review.
- Save a mod list and apply it to another profile using the original local files. Enabled and disabled states travel with the list. Keep the source installation available and check the destination for missing dependencies.
- Share a multiplayer mod list from **Installed → Library tools → Mod lists → Share current profile**. Send the `.vfprofile` to friends. They can choose **Import shared profile** to compare versions and review missing active mods from the live catalogs. No game files, settings or credentials travel with the list.

### Manage runners and saves

- Compare personal FPS, hardware-matched community sessions and Portwatch reports. **Runners → Stats & controls** includes a live XInput controller view, per-runner keyboard and mouse bindings with backup, and optional [TrueKeys](https://github.com/FiveNine/truekeys) setup for supported game folders. Nothing is installed or rebound automatically.
- No extra software is required for runners that report FPS in a window title or supported log. [PresentMon Console](https://github.com/GameTechDev/PresentMon/releases) is optional. See [recording and controls](Guide.md#performance-and-controls) for limitations.

- Detect, launch, hide and restore profiles. Choose a default, open its mod folder or pick a custom executable.
- Browse runner builds with hardware filters, community compatibility reports and separate warnings for unreviewed sources. Check for updates, verify installed files and review the download before installing.
- Choose an installation folder and seed an empty save directory from a watched source. Existing saves are skipped. Each new installation gets an independent copy. Later progress does not sync between runners.
- Preview installed or retired builds before removal. **Remove entire folder** includes local mods, settings and saves. Check the path and back up anything you want to keep.

### Review files and troubleshoot

- Check VirusTotal summaries by SHA-256. Identical files share one result. Review individual reports, refresh unknown results or explicitly submit a file for analysis. Continue from runner review to installation without downloading twice.
- Add optional GitHub and GitLab tokens or a VirusTotal API key in **VirusTotal & keys**. Choose session-only storage or encryption for your Windows account. Provider limits still apply.
- Expand the action log to see download progress, retries and failure details. Review recent scans and external setup changes. Future updates show changes on first launch and keep previous public notes under the version number.
- Take a break with the hidden Midnight Blackjack table.

## Before enabling third-party files

Mods and installers can run code on your PC. Compatibility reports describe whether a build works. They do not establish that it is safe. Review the publisher and detections before proceeding. A missing report is unknown, and zero detections cannot guarantee safety.

Automatic VirusTotal lookups send hashes. Keyless checks register a service identity for the current Windows user. Submitting a file sends its contents to VirusTotal and may share them with security partners. Never submit private files. Settings and profile data live under `%LOCALAPPDATA%\G6Manager`.

See the [full guide](Guide.md) for installation layouts, archive limits, update rules, backups and troubleshooting. When [reporting an issue](https://github.com/TerZenn/ViceForge/issues), include the app version, runner version, relevant download link and the error from the log. Remove tokens and private paths first.

## Build from source

Developers need Windows x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Run `./Publish.ps1` in the repository root with PowerShell to build the standalone executable. Keep settings, signing keys, downloaded mods and generated files out of Git.
