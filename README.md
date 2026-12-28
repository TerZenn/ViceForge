# ViceForge 1.0.5

Windows x64 mod manager for Portwatch and aVIary. Discover Mods combines matching projects. Select a mod to see its description. Mod page opens the source listing inside ViceForge using an isolated WebView2 session. Downloads and off-site navigation are blocked in the viewer. The signed aVIary index is verified with the public key from CrumbleCode/aVIary. Unsupported formats remain visible. Check updates compares unlinked plugin hashes to signed binary history and current release digests. It can download up to 128 MiB of checksum-backed ZIPs per check for Defender scanning and in-memory plugin comparison. Manual linking remains available for uncertain matches. Scan alerts in VirusTotal retain the latest 30 results in memory. Engine counts cannot confirm a false positive. GitLab releases support ZIP, ASI and DLL links to generic packages, uploads and raw files from the listed project. ViceForge checks matching .sha256 attachments when available. Supports launcher profiles, mod toggles, ZIP installation, Microsoft Defender checks and manual or API-based VirusTotal review.

## Build

Use Windows with the .NET 10 SDK and run `./Publish-Portable.ps1` in PowerShell. Distribute only `Portable/1.0.5/ViceForge.exe`. The embedded report viewer uses Microsoft Edge WebView2 Runtime.

Keep profiles, API keys, game files and generated builds out of Git. A clean scan cannot guarantee a mod is safe.

## Release notes

Before each release, add Notes/<version>.txt using the exact project version. Separate entries with a blank line and put the heading on the first line of each entry. The build embeds all versions for offline history and fails if it is missing. Use these changes in the GitHub release notes too.
