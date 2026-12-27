# ViceForge 1.0

Windows x64 mod manager for Portwatch. Supports launcher profiles, mod toggles, ZIP installation, Microsoft Defender checks and manual or API-based VirusTotal review.

## Build

Use Windows with the .NET 10 SDK and run `./Publish-Portable.ps1` in PowerShell. Distribute only `Portable/1.0/ViceForge.exe`. The embedded report viewer uses Microsoft Edge WebView2 Runtime.

Keep profiles, API keys, game files and generated builds out of Git. A clean scan cannot guarantee a mod is safe.
