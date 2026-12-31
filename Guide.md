# Vice Forge Launcher guide

## VirusTotal checks and submissions

Checks send SHA-256 hashes. Without a personal key Vice Forge registers once with [VirusTotal AI](https://docs.virustotal.com/docs/vtai-overview) using the program name and version. It saves the service token separately under the current Windows user's G6Manager folder with Windows data protection. Clearing personal keys leaves this service identity available for keyless summaries. Automatic retrieval of detailed vendor reports requires a personal VirusTotal key. The Report button opens the official report inside the app.

The results window distinguishes missing reports from failed checks. **Submit file** is available for a missing report while the file remains accessible. Check the filename and sharing notice, then use **Copy file path** and paste into the official upload form's picker. Verify the file and confirm on VirusTotal. Submissions may be shared with security partners and the community. Do not submit private files. During review, choose **Refresh unverified** after analysis. Temporary downloads are still cleared when the installation ends.

Identical hashes share one lookup per batch. Completed reports stay in memory for up to one hour. HTTP 429 triggers up to two retries for waits of two minutes or less. Longer waits are shown for later retry. A missing report or zero detections cannot establish safety.

## Multi-component mods

Vice Forge groups entries from the same managed installation. It can also rebuild a group from a single saved ZIP comparison when the component paths and SHA-256 hashes match the selected runner. If an older installation has no comparison, choose **Installed → Library tools → Compare ZIPs**. A shared repository or similar filename alone is insufficient.

Choose **Show components** to inspect individual files and **Group components** to collapse them again. Enabled and disabled components stay separate so you can see mixed states. Recovering a group does not grant permission to clean up shared files.

## Share mods with friends

Open **Installed → Library tools → Mod lists**. Choose **Share current profile**, or select a saved list and choose **Share saved list**. Review the details and send the saved `.vfprofile` file to your friends. It contains names, catalog identifiers, versions and on/off states. It excludes files, paths, settings, saves, loaders and credentials.

Select the destination runner and choose **Import shared profile** from the same menu. Compare the list before you download. Vice Forge offers missing active mods from live catalog listings and keeps the usual review and VirusTotal checks. If the latest release differs from the shared version, you can decline it. Skipping a mod lets you stop the queue. Completed installations remain in place.

Check the final comparison for version differences, disabled entries and extra active mods. Resolve those separately. Unlinked, ambiguous and unavailable entries need manual review. Matching the list alone does not verify identical builds, settings or multiplayer compatibility.

## Copy installed mods between profiles

On the source profile open **Installed → Library tools → Mod lists**, name a list and choose **Save current mod list**. Switch to the destination profile, open **Mod lists**, select the list, then **Review and apply**. Review compatibility and install required hooks separately before loading a save. Lists reference the original local files by path and SHA-256. Keep the original installation available and save a new list after changing files.

The copy includes enabled and disabled entries, VISE packages, tracked resources and matching files from Compare ZIPs. Untracked files, shared loaders, saves and launcher settings are outside the list. Existing entries and conflicts are skipped and existing configuration files are preserved. Review the log for skipped mods. Copies are committed per mod, so canceling leaves previously completed mods in place. Forgetting a list leaves all installed files alone.

## Accounts and recovery

Open **VirusTotal & keys** for optional GitHub and GitLab read-only tokens and a VirusTotal key. Keys are session-only unless you choose Windows user encryption. Clear all and Apply to forget them. Provider keys are scoped to their own API endpoints. They do not change anonymous limits on ordinary web downloads or grant unlimited scans.

When Vice Forge cannot map a ZIP, select a build and its required resources, choose a destination, and review the proposed paths. Archive checks still apply. Assign selected files to supported launcher folders, exclude unwanted variants, or choose a bundled installer. Retries reuse the temporary download. Completion or cancellation clears it. External installers can leave changes behind.

PhoneKit's companion host is checked and installed alongside its plugin without launching setup. Carbon VI keeps its marker and nested runtime in the CarbonVI folder. Only enable mods you trust.

## Launcher catalog

Startup and **Check updates** refresh the [signed list](https://github.com/TerZenn/ViceForge-Catalog/blob/main/launchers.json). The four existing publisher feeds use their own stable releases. New fork entries are limited to a specific reviewed GitHub release, package SHA-256 and set of executable hashes. Downloads of added forks pause if the signed catalog cannot be refreshed. A signed review records what the reviewer checked. It cannot guarantee the absence of malware.

GTAHub launcher downloads accept the Lucia HTTPS mirror only for the same repository, release, numeric attachment ID and filename. Vice Forge checks the package length and available publisher SHA-256 from the release metadata, release notes or SHA256SUMS file before review. Matching publisher hashes establish file integrity only. Installed and retired cards read icons from local executables. Release publisher avatars and initials are fallbacks. The signed catalog remains independent of third-party manager lists.

Launcher filters use local Windows build, x64, AVX2, installed RAM and DXGI hardware adapters including dedicated memory. Specs stay local. My PC requires a matching vendor rule or a playable Windows and GPU pair in Race. Platform filters include community results even when the download is Windows only. Community reports cannot guarantee performance or approve downloads. Unknown results remain visible by default. Signed fork reviews may include Requirements with OS, Vendors, MinBuild, RamGB, VideoGB, NeedsAvx2 and RTX. SandBar checks follow its [requirements](https://github.com/SandBar-developer/VIctory-SandBar). Drivers, SSD and Resizable BAR need manual verification.

Vice Forge reads the [Portwatch Race](https://portwatch-vi.xyz/#race) community and tracker feeds alongside the signed list. Race is supplemental. Only the signed catalog can approve new forks. Matching Race and GTAHub records share a card and use the entry with the most testers. A missing Race entry or an outage does not block an approved source. Portwatch scores describe compatibility, not malware risk. The existing Darner and Vodka Continued entries use explicit community identities for scores only. Their download hosts remain unchanged. Americas Launcher is a manager and is excluded from game profiles. Scans still detect supported game launchers inside it.

Removed sources stop offering downloads. An HTTP 451 disables the feed for the session. Network timeouts do not retire launchers. **Retired launchers** lists installed copies only. A cancellable scan shows progress while reading the folder. The preview renders only visible paths, and the folder is checked again before recycling. Use **Remove build** on an installed card or expand **Retired launchers**. Review the full folder path and contents. **Remove entire folder** asks Windows to recycle the whole dedicated build directory, including mods, settings and local saves. Cancel if Windows offers permanent deletion and you need recovery. Files outside the build stay in place. If the watched save source is inside, Vice Forge copies and verifies the recognized slots under `%LOCALAPPDATA%\G6Manager\SaveBackups` and switches to that copy. Shared or protected folders and linked files block removal.

### Maintaining the catalog

Use PowerShell 7 on the signing PC under the original Windows account. Keep the DPAPI-protected LauncherCatalog.key private and outside version control. Do not rotate it without also updating the public key in the application. Increment payload.Revision on each change. Enabled lists built-in repository IDs. Remove a repository from Enabled or a review from Forks to retire it. Never substitute another publisher under an existing ID.

For a new or updated fork, verify publisher identity and provenance, examine the package and all bundled code, review exact VirusTotal reports and test installation, startup and save compatibility in isolation. Record Name, Repo, Family, Tag, Package, Sha256, ExeHashes (all staged EXEs), Reviewed (YYYY-MM-DD), Test (brief result), StartupPassed and ReportsClear. Both flags must be true. Retain the review evidence privately. Never include private paths, tokens or user data.

Save only the payload object locally under obj and run `./Sign-LauncherCatalog.ps1 -InputFile obj/list.json`. Validate the signature and test the new list before publishing only obj/launchers.json to the catalog repository as launchers.json on main. Restore a prior list by signing it with a higher revision.

## Performance and controls

Open **Runners → Stats & controls**. Cards can show multiple figures. Local readings cover the selected installation and version. Portwatch figures are labeled with their hardware group and can include historical results. The separate [community session feed](https://vice.kirbybirdies.com/api/sessions?limit=200) provides recent shared measurements. Only Windows sessions with at least ten measured seconds and a valid average count. Each qualifying session counts once in the mean. **Similar PC** requires a matching GPU model, recognized CPU model and RAM within 25% or 2 GB, whichever is larger. When an exact group is empty, the launcher labels GPU-only or broader Windows results separately. The highest-memory compatible adapter is used. Resolution, settings, game versions and mods can change performance. Hardware matching is local. No PC specs or session details are sent with the feed request.

Under **Controls**, select a runner and click a control on the gamepad to jump to its keyboard or mouse mapping. The preview works without a connected controller. With an XInput pad, pressing buttons lights them up and tilting the sticks moves them in their sockets. The live view runs while this panel is active. No settings change until you confirm.

### Finding runners

Open **Runners** and select **Top 10 + essentials** to show installed runners, the highest-scoring active Portwatch projects with tester data, Coroq, Vodka Continued and the separate Vodka archive. Equal scores favor more testers. Hardware filters still apply. Clear the checkbox to see the full catalog. Missing rankings automatically fall back to the full catalog.

Rankings cannot add a download host. Projects without a supported source are listed for information only. The launcher checks recent stable releases in publisher order for a supported Windows package. Reviewed forks stay pinned to the approved tag and hashes. Entries with missing or zero file sizes cannot be installed. The Vodka archive is unreviewed and separate from the retired original installation.

**TrueKeys** is optional native keyboard and mouse support. It is separate from editing controller mappings. Select TrueKeys in Controls, choose the folder containing the supported game.exe and approve the download. Vice Forge checks the GitHub digest and offers VirusTotal review before a separate install confirmation. TrueKeys replaces the game’s FidelityFX loader while preserving its original and manages truekeys.ini. All runners sharing those game files may be affected. Check for conflicts with existing native controls. To update or remove it, choose the same folder again. Back up TrueKeys settings before removing it. See the [official supported build and compatibility notes](https://github.com/FiveNine/truekeys#supported-build).

Start the game through Vice Forge and keep the launcher open until the game exits. After 15 seconds it samples FPS once a second from the game window or new lines in common runner logs. Missing samples are skipped. A session needs at least five seconds of readings. Menus and loading may affect the result. Performance shows up to 20 sessions per installation on this hardware, across versions, weighted by recorded time. Click Performance again to refresh. Use Stop recording or Clear history to manage local data. No logs or measurements are uploaded.

For games without built-in readings, optionally select a trusted [PresentMon console executable](https://github.com/GameTechDev/PresentMon/releases). Check its publisher and hash before approving. Vice Forge stores the path and SHA-256 locally, refuses a changed executable and reads presentation intervals for the game process. This measures application presents, not necessarily displayed frames. If Windows denies tracing, native readings still work. Vice Forge does not elevate, install drivers or change group membership. Disconnect the counter before replacing it.

Close the game and select Controls, then choose the installation and check the folder shown. Edit actions in an existing flat UTF-8 bindings.ini alongside the game or in its installation root. Supported inputs include letters, digits, F1–F12, arrows, Ctrl, Shift, Space, Mouse1–Mouse5 and none. Click Apply to selected runner and confirm the destination. Restore previous swaps back to the last backup. Switching tabs or closing discards unsaved edits. Runners with other layouts need their own settings.

## Runner downloads and updates

The Runners tab supplements signed discovery and Portwatch hardware reports with additional unreviewed runner publishers. These include Suspect Classic and Native, Coroq, Gimzzy, LarpCity, Larp AMD, Bogdy, Vodka RDNA, Tequila, WingVIn, Original CNF and FoxHound. The launcher checks those publishers for updates and tracks each Suspect engine independently. Only matching stable Windows packages are offered. Source-only and unsupported packages may be listed without a download. These are separate from signed reviews. Review the warning and VirusTotal results before installing or updating. Missing results remain unknown. HTTP 451 blocks a source. No catalog commands or build scripts are executed.

Each VirusTotal review shows one result per unique SHA-256 across all selected files. All original files still participate in installation and tracking. Runner reviews show download progress, package inspection and report lookup status. Cancel stops the review before installation.

Use **Check VirusTotal** on a runner card to review a package before choosing a folder. If the publisher supplies a SHA-256, **View package report** opens the existing report without downloading. **Download & check VirusTotal** checks the temporary package and staged binaries. Continue from the results to choose a folder or review an available update using the same download. You can reopen the results at the final confirmation. Cancel to discard the temporary files.

VirusTotal submission requires a nonempty file up to 650 MB and explicit confirmation. Larger files still support hash lookups. A report for an archive may not cover every file inside.

Open **Runners** to check publisher releases, choose a Windows asset and select the parent folder for a new installation. Startup checks detected builds. Update appears when a newer comparable stable version and a supported asset are available. Unknown builds can be opened via **Add unlisted runner** under Launcher Profiles. Source-only releases, scripts and unrecognized archives require manual setup. Updates retain saves and mods and back up replaced files under %LOCALAPPDATA%\\G6Manager\\BuildBackups.

Use **VirusTotal results** for an installed launcher's executables, managed libraries and original package. **Verify files** compares managed files with the recorded installation hashes. VirusTotal lookups send hashes only. Open **VirusTotal → Last scan results** to revisit the latest batch. Three or more malicious or suspicious results on a single file require explicit acknowledgment. Smaller counts still appear. Unavailable reports are unverified. In keyless mode, you can turn off the extra prompt for unavailable results in VirusTotal settings.

GitLab releases include same-project downloads linked in release notes and attachments. For numbered ZIP sets like Vice Custom Imports, choose a release pack, then select additional packs. The core pack is included when identified. The manager checks each download and merges selected files into one tracked installation. Optional Studio tools are excluded from managed installation. Streamed ZFT files follow the selected profile's mods folder. Check the author's hook requirements and launcher compatibility before use.

Choose **Save source** and browse to a backup or game saves directory. While open, the app checks the folder every 12 seconds. It reads it again during each new installation and copies an independent snapshot into the empty data/7952987A/saves tree. Existing saves and launcher updates are skipped. The source stays untouched. No settings files or junctions are changed. The default is the launcher's own data directory with specific rules for Vodka, Larp More Better, Darner and VIctory. For unusual layouts, select a profile, choose its data folder under **Save source** and use **Apply and copy now**. Close launchers before copying. Keep a separate backup for incompatible game builds.

Hide a launcher with its minus button and restore it from **Hidden launchers**. Hidden profiles survive rescans and restarts. Hiding a default launcher asks before clearing the default.

ZIP and 7z files allow up to 65,536 entries, 1 GiB per file and 2 GiB total extracted data per archive. Numbered packs retry HTTP 429 responses up to four times per request using Retry-After (up to 15 minutes) or 15, 30, 60 and 120 second delays. Canceling clears the batch. For numbered ZIP sets, each archive retains these limits. The selection may contain up to 65,536 files and 16 GiB expanded across all packs. Vice Forge checks available space and extracts directly into temporary staging without writing a second combined ZIP. For .7z downloads or imports, install [7-Zip](https://www.7-zip.org/download.html) in Program Files. Independent archives are reviewed separately. Split volumes and encrypted archives are unsupported.

Choose a profile and click **Launch** to open its detected executable. Drag the handle above the action log or focus it and use the arrow keys to resize it. Double-click the handle to reset it.

Use **Update selected** for a single release review or **Update all** to check the current launcher and include all available updates, even those hidden by search. After one batch confirmation, locally confirmed mods with a single matching stable build and unchanged entry set install automatically. Required installers, ambiguous builds and VISE package replacements retain review. Optional setup tools and nested ZIPs are ignored for automatic updates. Both keyless and personal API checks support automatic summaries. Results above the threshold or unverified files return the update to interactive installation review.

**Mod options** includes file details, scanning, linking, local compatibility notes and removal. **Library tools** includes update checks, ZIP comparisons, profile scanning, component view, setup history and Trash. Marking a mod as working only updates a local preference for its installed path. Launcher icons come from detected executables when available.

Startup checks linked releases once per profile per session. Use **Check updates** to refresh manually. **Find launchers** searches only checked drives. Existing profiles remain available. Multi-entry installs share one Installed row when their activation state matches. Compare ZIPs counts distinct matching archives.

Use **Set as default** to remember the selected launcher across restarts. **Open mod folder** opens the selected mod directory or the first existing mod location from Discover.

After **Compare ZIPs**, matching components with identical archive records and activation states share a single row and toggle. **Show components** exposes individual files for removal and troubleshooting. Mixed states remain separate. Release notes offer a Windows Security protection history shortcut. ViceForge does not change exclusions.

Windows x64 mod manager for Portwatch and aVIary. Discover Mods combines matching projects. Select a mod to see its description. Mod page opens the source listing inside ViceForge using an isolated WebView2 session. Downloads and off-site navigation are blocked in the viewer. The signed aVIary index is verified with the public key from CrumbleCode/aVIary. Unsupported formats remain visible. Check updates compares unlinked plugin hashes to signed binary history and current release digests. It can download up to 128 MiB of checksum-backed ZIPs per check for in-memory plugin comparison. Manual linking remains available for uncertain matches. Scan alerts in VirusTotal retain the latest 30 results in memory. Engine counts cannot confirm a false positive. GitLab releases support ZIP, ASI and DLL links to generic packages, uploads and raw files from the listed project. ViceForge checks matching .sha256 attachments when available. Supports launcher profiles, mod toggles, ZIP installation, manual or API-based VirusTotal review.

## Compare existing mods

Open Installed and choose **Compare ZIPs**. ViceForge uses live Portwatch project releases and signed aVIary archive history. It can look through up to 100 GitHub or GitLab releases, trying up to eight checksum-backed ZIPs per entry and 1 GiB per run. A recorded version restricts comparisons to that release. For unknown versions, ViceForge prefers a complete match and otherwise shows a matching candidate. Multiple releases can contain identical files. **Check updates** also checks previously unmatched entries using a smaller 128 MiB budget and current releases. No installer runs. Only local tracking records are saved.

Select a mod and open **Associated files** for the last comparison. Paths are relative to the active layout even when an entry is disabled. Exact, changed and missing files are listed. A matching hash establishes identical contents, not origin or exclusive ownership. Review optional removal of unchanged private resources carefully. Modified, uncertain and known shared companions are excluded. Re-run after changes. Unsupported layouts and missing checksums can prevent a match.

## Discovery and import

Discover Mods stays open after installation with the current selection, filters and scroll position. Combine a site, category and search text. Popular ranks by repository stars. Newest uses the listing date or repository creation date. Most downloaded uses published counts when available and places missing data last.

Drop local ZIP, 7z, ASI or DLL files into the app or select Import mod. Review each file separately. Originals stay in place. ViceForge checks installed entries against live catalogs at startup, profile changes and refresh. Unique name matches are labeled unverified and require confirmation before updating. Exact hash matches can establish a version. Ambiguous matches are left for review. Nested ZIP previews show up to 500 names without installing inner files. Skip bundled source archives to continue.

ViceForge does not invoke Defender or change Windows protection. SHA-256 checks identify files but do not establish safety. Automatic checks send hashes only. Uploading through the official VirusTotal form requires your separate approval.

ZIPs can offer EXE, CMD, BAT and SH installers alongside plugins. Choose **Run selected installer** to review the file hash and VirusTotal report, then confirm **Run installer**. Windows users should select Install-VISE.cmd for the VISE runner bundle or install.bat for Kerosene. SH requires Git Bash under Program Files. The installer runs interactively in its own folder with all archive companions available, including nested ZIPs. Its files and child processes can change your PC outside ViceForge. A report on the selected installer does not verify its dependencies. Wait for all child setup windows to finish before clicking OK. ViceForge compares SHA-256 snapshots of the selected runner's native mod, plugin, scripts and packages directories, and top-level runner configuration and binaries. It records observed changes in **Setup history**. Changes outside those paths and earlier installations cannot be reconstructed. Avoid concurrent edits while setup runs. Third-party installers control their own writes and ViceForge cannot undo replacements.

New recognized entries appear in Installed. External updates require an enabled target so setup does not create duplicate copies. Known shared components stay protected. Only newly added, unchanged, uniquely attributable companion files matching the bundle are eligible for optional cleanup. Unknown dependencies, modified settings and pre-existing resources are retained. A snapshot cannot identify every dependency or prove which process wrote a file.

Choose **Skip installers and continue** when managed installation is available to merge the mod without launching setup. Core loader bundles require external setup. Cancel closes the dialog without installing.

## Nested ZIP installation

ViceForge checks each branch for plugins before extraction. It maps ASI and DLL files to the selected launcher folder or an explicit supported mods, plugins or bin\mods path. Review the archive paths and destinations before installing. Conflicting builds, protected components and missing update targets stop installation before any game files change.

## Launcher and hook layouts

Select the actual runner in the launcher list. Use Find launchers for installations outside the selected folder. Check the review paths before installing. Set up the required loader separately.

| Runner or hook | Destination |
| --- | --- |
| VIctory and Darner | %LOCALAPPDATA% under victory or darner, then mods |
| VIctory GPU builds, Tequila and Vodka Continued | mods beside the runner |
| Larp including bin builds | mods at the installation root, beside the executable or existing local AppData larp mods |
| Vodka and ReVIctory | runner mods or an existing per-user mods directory |
| Scarlett | plugins beside the runner |
| VISE | plugins, scripts and packages beside the actual executable |
| ViceHook and RhaiHook | scripts and RhaiHook/scripts respectively inside the native mods directory |

[Runner guide](https://github.com/0x000NULL/vicehook/blob/main/docs/wiki/launchers.md) · [ViceHook scripts](https://github.com/0x000NULL/vicehook/blob/main/docs/wiki/add-mods.md) · [VISE](https://github.com/letilav0/VISE) · [RhaiHook](https://github.com/itimoreo/rhaihook)

Americas is a wrapper. Select the runner it launches. Custom hook paths such as Coroq or Kelvaroq and A6 subpackages require manual setup. Hook detection checks files only. Verify launcher settings and hook logs in game. For dual loaders select plugins for VISE or the native mods folder for ViceHook. Explicit archive directories can override this choice.

ZIPs may include .pack textures, loose Luau entries, Lua main.lua directories and Rhai scripts. Review each entry before enabling it. Supporting files are copied during installation. Managed installs preserve custom script assets such as .vian files. Path validation, protected binaries, ownership and conflict checks still apply. Setup scripts and build sources are excluded from managed installs. Named install, instalar and setup PS1 scripts in ZIPs can be reviewed and launched under Windows PowerShell policy. For Leonida Viva 2.1 ViceForge offers the mod-only installer with the selected runner path.

GitHub installs look for a published prerelease if no stable asset is available. Include prereleases searches the latest 100 releases for the newest compatible file type. Drafts are excluded. Preview builds require confirmation.

## VISE packages

Install VISE separately. For ZIPs with one packages/<id>/vise.mod.json using vise.mod.v1, ViceForge validates the ID and declared plugin and script paths, then hashes the runtime files. The existing VirusTotal policy applies to the archive and native plugins. Luau scripts do not receive individual VirusTotal lookups. Multiple manifests are rejected.

The manager moves the entire package between packages/.disabled and packages beside the launcher executable. Choose **Install and enable** or **Install disabled** at final review. Existing loose entries retain their state on update. Skipping a manual VirusTotal report does not override a detection or constitute a clean result. Updates move the previous directory including its private settings to Trash. Deleting a package moves its entire directory to Trash. Restore requires a free package ID. A mod's game build, VISE version requirements and behavior still need user review.

## Release history for contributors

The public series starts at 1.0 with no release notes. For each later version create `PublicNotes/<version>.txt` before building. Separate entries with a blank line and put the heading on the first line of each entry. Include the same changes in the GitHub release. The older `Notes/` directory documents development builds and is excluded from the app.

## Launcher updates

The startup check uses the latest stable release of TerZenn/ViceForge. The app waits for other work to finish before offering an update. An offline check logs the reason without preventing startup. Click the version number and choose **Check for updates** to retry. Mods and runners have separate update controls.

Choose **Later** to defer. **Download & restart** downloads to a temporary file beside the current executable. Cancel during download to keep the original version. Vice Forge checks the signed metadata and file contents before restarting. A missing signature, wrong version or modified download stops the update. The launcher runs with the same Windows permissions as before.

When updating, Vice Forge renames the original to a versioned .bak file, puts the new EXE under the original name and waits for the new process to signal startup. If that fails, it attempts to restore the original. If Windows prevents recovery or the new app fails after startup, close both copies, move the new EXE aside and rename the backup to the original EXE name. After verifying the new version, you can remove old backups. This backup covers the app only.

### Publishing signed updates

On the signing PC run `./Sign-Update.ps1` with PowerShell 7 against the verified standalone build. Include its exact HTML comment on its own line in the GitHub release description. Use the tag matching the product version with a v prefix, and keep GitHub’s asset name `Vice.Forge.Launcher.exe`. The signature covers the platform, version, asset name, byte length and SHA-256. Changing the EXE requires a new scan and signature. Keep the signing key private.
