# ViceForge 1.0.7

Windows x64 mod manager for Portwatch and aVIary. Discover Mods combines matching projects. Select a mod to see its description. Mod page opens the source listing inside ViceForge using an isolated WebView2 session. Downloads and off-site navigation are blocked in the viewer. The signed aVIary index is verified with the public key from CrumbleCode/aVIary. Unsupported formats remain visible. Check updates compares unlinked plugin hashes to signed binary history and current release digests. It can download up to 128 MiB of checksum-backed ZIPs per check for in-memory plugin comparison. Manual linking remains available for uncertain matches. Scan alerts in VirusTotal retain the latest 30 results in memory. Engine counts cannot confirm a false positive. GitLab releases support ZIP, ASI and DLL links to generic packages, uploads and raw files from the listed project. ViceForge checks matching .sha256 attachments when available. Supports launcher profiles, mod toggles, ZIP installation, manual or API-based VirusTotal review.

## Discovery and import

Combine a site, category and search text. Popular ranks by repository stars. Newest uses the listing date or repository creation date. Most downloaded uses published counts when available and places missing data last.

Drop local ZIP, ASI or DLL files into the app or select Import mod. Review each file separately. Imported files start unlinked and originals stay in place. Nested ZIP previews show up to 500 names without installing inner files. Skip bundled source archives to continue.

ViceForge does not invoke Defender or change Windows protection. SHA-256 checks identify files but do not establish safety. Use VirusTotal for manual reports or configure a personal API key for automatic reputation checks. Only hashes are submitted by ViceForge.

For ZIPs without plugins or a VISE manifest, the manager can launch a selected standalone EXE after VirusTotal review and explicit confirmation. Only that EXE is staged, so installers requiring adjacent files may fail. The installer controls its own prompts and changes. ViceForge cannot roll back those changes.

## Nested ZIP installation

ViceForge checks each branch for plugins before extraction. It maps ASI and DLL files to the selected launcher folder or an explicit supported mods, plugins or bin\mods path. Review the archive paths and destinations before installing. Conflicting builds, protected components and missing update targets stop installation before any game files change.

## VISE packages

Install VISE separately. For ZIPs with one packages/<id>/vise.mod.json using vise.mod.v1, ViceForge validates the ID and declared plugin and script paths, then hashes the runtime files. The existing VirusTotal policy applies to the archive and native plugins. Luau scripts do not receive individual VirusTotal lookups. Unsupported loose scripts and mixed packages are rejected.

The manager moves the entire package between packages/.disabled and packages beside the launcher executable. New installations and updates start disabled. Updates move the previous directory including its private settings to Trash. Deleting a package moves its entire directory to Trash. Restore requires a free package ID. A mod's game build, VISE version requirements and behavior still need user review.

## Build

Use Windows with the .NET 10 SDK and run `./Publish-Portable.ps1` in PowerShell. Distribute only `Portable/1.0.7/ViceForge.exe`. The embedded report viewer uses Microsoft Edge WebView2 Runtime.

Keep profiles, API keys, game files and generated builds out of Git. A clean scan cannot guarantee a mod is safe.

## Release notes

Before each release, add Notes/<version>.txt using the exact project version. Separate entries with a blank line and put the heading on the first line of each entry. The build embeds all versions for offline history and fails if it is missing. Use these changes in the GitHub release notes too.
