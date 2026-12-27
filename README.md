# ViceForge 1.0.1

Windows x64 mod manager for Portwatch. GitLab releases support ZIP, ASI and DLL links to generic packages, uploads and raw files from the listed project. ViceForge checks matching .sha256 attachments when available. Supports launcher profiles, mod toggles, ZIP installation, Microsoft Defender checks and manual or API-based VirusTotal review.

## Build

Use Windows with the .NET 10 SDK and run `./Publish-Portable.ps1` in PowerShell. Distribute only `Portable/1.0.1/ViceForge.exe`. The embedded report viewer uses Microsoft Edge WebView2 Runtime.

Keep profiles, API keys, game files and generated builds out of Git. A clean scan cannot guarantee a mod is safe.
