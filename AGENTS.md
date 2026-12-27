# ViceForge project workflow

After completing and testing requested ViceForge changes, commit and push the relevant source, assets and documentation to the private TerZenn/ViceForge GitHub repository. Check remote history first, preserve existing changes and never force-push. Exclude secrets, local settings, game files, downloaded mods and generated builds. Verify the remote commit and report any sync failures.

## VirusTotal release checks

For each future ViceForge update prepared for distribution, calculate the SHA-256 of the final portable ViceForge.exe after any signing. Look up that hash on VirusTotal and submit the exact executable for analysis or reanalysis. Standard submissions may share the binary with security partners. Keep internal test builds, source, user data, keys and mods out of submissions.

Verify the completed report matches the release hash. Include the VirusTotal report link, SHA-256 and dated detection count in GitHub release notes. Investigate and report detections before distribution. If submission or verification is blocked, state that the scan is unverified. Never imply a clean scan guarantees safety. Repeat the check if the executable changes.
