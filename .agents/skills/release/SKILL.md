---
name: release
description: >-
  Cut a new ImprovedBots release: update CHANGELOG.md and the top summary line of
  docs/steam-workshop-description.bbcode, commit, tag and push a GitHub Release via
  Scripts/release.ps1, and publish to Steam Workshop via Scripts/publish.ps1.
  Use whenever the user asks to release, tag a version, or publish to Steam Workshop.
---

# Release & Publish ImprovedBots

Run from the repository root (`c:\src\improved-bots`) on a clean `main` branch.

## Steps

1. **Verify clean state & target version**
   - Confirm `git rev-parse --abbrev-ref HEAD` is `main` and `git status --porcelain` is clean (commit any pending fixes first).
   - Confirm the target SemVer version (e.g. `0.4.9`).

2. **Update `CHANGELOG.md`**
   - Audit entries under `## [Unreleased]` against `.agents/rules/changelog.md` (plain player-facing language only — no code symbols, XML tags, slot/enum names, or raw prefab IDs).
   - Keep an empty `## [Unreleased]` heading at the top and move the release notes under `## [<version>] - <YYYY-MM-DD>`.
   - Update the compare links at the bottom (`[Unreleased]: .../compare/<version>...HEAD` and `[<version>]: .../compare/<prev>...<version>`).
   - Verify note extraction:
     ```powershell
     pwsh -NoProfile -ExecutionPolicy Bypass -File Scripts/changelog.ps1 -Mode Extract -Version <version>
     ```

3. **Update `docs/steam-workshop-description.bbcode`**
   - Update **only the very top line** to a single, very brief summary covering all changes in this release:
     ```text
     Version <version>: <very brief single-line summary>
     ```
   - **Body sections:** Generally leave the rest of the file untouched. Only major new features get a section, and you **must ask the user to confirm** what (if anything) should be added there before modifying body sections.

4. **Commit release metadata**
   - Stage `CHANGELOG.md` and `docs/steam-workshop-description.bbcode` and commit with message `Release <version>`.

5. **Tag, push, and build GitHub Release**
   ```powershell
   pwsh -NoProfile -ExecutionPolicy Bypass -File Scripts/release.ps1 -Version <version>
   ```
   - Supports `-PreRelease`, `-DryRun`, and `-NoWatch`.
   - Wait for the GitHub Actions `release.yml` workflow to finish with exit code `0` and confirm `ImprovedBots-<version>.zip` and `SHA256SUMS.txt` are attached.

6. **Publish to Steam Workshop** *(when publishing to Steam)*
   ```powershell
   pwsh -NoProfile -ExecutionPolicy Bypass -File Scripts/publish.ps1 -Tag <version>
   ```
   - `publish-workshop.yml` reads `docs/steam-workshop-description.bbcode` from `main` and uploads the verified GitHub Release archive to Steam Workshop.
   - Wait for `publish-workshop.yml` to succeed with exit code `0`.
