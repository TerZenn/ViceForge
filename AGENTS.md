# ViceForge project workflow

After completing and testing requested ViceForge changes, commit and push the relevant source, assets and documentation to the public TerZenn/ViceForge GitHub repository. Check remote history first, preserve existing changes and never force-push. Exclude secrets, local settings, game files, downloaded mods and generated builds. Verify the remote commit and report any sync failures.

Use automated regression and integration tests for routine releases. No manual EXE swap or desktop test is required before publishing. If the owner specifically requests a live desktop test, check Portable/History/LocalTesting.md if present and verify the approved executable and profile first. Leave the installed copy available for in-app upgrades.

Before pushing to GitHub or submitting the release executable to VirusTotal, test the full affected user journey, including the next action after each dialog, cancellation, failures and cleanup. Fix observed bugs and missing steps in the workflow and retest first. For runner checks, verify that results lead to installation or update confirmation without downloading twice. Cancel before writing to a live profile unless explicitly authorized. Keep changes local while verification is pending.

## VirusTotal release checks

For each future ViceForge update prepared for distribution, calculate the SHA-256 of the final standalone Vice Forge Launcher.exe after any signing. Look up that hash on VirusTotal and submit the exact executable for analysis or reanalysis. Standard submissions may share the binary with security partners. Keep internal test builds, source, user data, keys and mods out of submissions.

Verify the completed report matches the release hash. Include the VirusTotal report link, SHA-256 and dated detection count in GitHub release notes. Investigate and report detections before distribution. If submission or verification is blocked, state that the scan is unverified. Never imply a clean scan guarantees safety. Repeat the check if the executable changes.

## Automatic GitHub releases

Debug builds and restart probes are local-only. Never upload them to GitHub or VirusTotal. Distribute only the verified standalone Release EXE from Builds/<version>/.

The owner authorizes publishing each completed ViceForge application update to the public TerZenn/ViceForge repository without a separate request or confirmation. Skip documentation-only edits and intermediate test builds. Respect any explicit request to hold a release.

Choose the next unused version (patch by default), update the version and build paths, run the regression suite, and build the final standalone Windows x64 executable. Complete the source sync and VirusTotal checks above. Pause publication and report any failed checks, unresolved detections or missing verification.

Publish a stable GitHub release marked Latest with tag v<version> at the verified source commit. Attach the exact scanned Vice Forge Launcher.exe as a release asset. Include user-facing changes since the previous release, upgrade instructions, the VirusTotal report link, dated detection count and SHA-256 in the notes. Preserve previous releases and repository visibility. Verify the published tag, commit, download link and asset digest against the scanned file. Return the release, download and report links and disclose any blockers.

## Public series
Public 1.0 has no in-app notes and a blank GitHub release body. Verify its scan and digest and provide the report separately. Starting with 1.0.1, include notes in the app and GitHub again. Use Builds/<version>/Vice Forge Launcher.exe and Publish.ps1. Keep pre-public EXEs under Portable and consult Portable/History/History.md and index.csv for earlier fixes. Never publish the local archive.
Keep Notes/ as pre-public history. Add new release notes to PublicNotes/<version>.txt starting with 1.0.1.

## Signed launcher updates
Starting at 1.0.1, run ./Sign-Update.ps1 under PowerShell 7 on the signing PC against the final verified EXE. Include its exact HTML comment on its own line in the GitHub release body. Verify the tag, Vice.Forge.Launcher.exe asset name, byte length, digest and signature against the public release metadata. Never publish an unsigned update or commit private signing material.
