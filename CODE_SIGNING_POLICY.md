# Code Signing & Verification Policy — TimePulse

Official TimePulse release binaries are currently **unsigned**. Free code signing via the SignPath Foundation is not yet active for this project; this policy will be updated when code signing is enabled in a future release.

## 1. Scope & Artifact Verification

This policy applies to **TimePulse**, an open-source Windows 11 world clock, optional weather, and visual timer desktop utility (part of the [SnapDeck](https://github.com/arpkan/snap-deck) suite).

- **Release artifacts:** Official tagged release builds (`v*.*.*`) produced automatically by public GitHub Actions CI workflows from this repository (`TimePulse-win-arm64.exe`, `TimePulse-win-x64.exe`, `TimePulse.Module.dll`, and `SHA256SUMS.txt`).
- **Digital signatures & SmartScreen:** Release binaries are not yet Authenticode-signed, so Windows SmartScreen may display an *"Unknown publisher"* warning on first launch (*More info → Run anyway*).
- **Integrity & provenance verification:** Every tagged release from v1.3.0 on includes:
  - `SHA256SUMS.txt` generated directly in GitHub Actions for checksum verification (also enforced by SnapDeck's in-app module updater).
  - Signed [GitHub Artifact Attestations](https://docs.github.com/en/actions/security-guides/using-artifact-attestations-to-establish-provenance-for-builds) (SLSA build provenance via `actions/attest`), verifiable with the GitHub CLI:
    ```bash
    gh attestation verify TimePulse-win-x64.exe --repo arpkan/time-pulse
    ```
- **Untrusted builds:** Local developer builds, pull-request preview builds, untagged commits, or third-party binaries not built from this repository's source tree are not official releases.

## 2. Team Roles & Release Approval

This project is maintained by a solo developer. Multi-Factor Authentication (MFA) is enforced on the GitHub maintainer account.

| Role | Member | Responsibility |
|---|---|---|
| **Author / Committer** | `@arpkan` | Writes and commits open-source code to the public repository. |
| **Reviewer** | `@arpkan` | Reviews all changes and external pull requests before merging to `main`. |
| **Approver** | `@arpkan` | Reviews and tags official releases published via GitHub Actions. |

## 3. Privacy Policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- **No telemetry or analytics:** TimePulse collects zero usage metrics, crash reports, or personal data.
- **Optional weather & city search:** When Live Weather or online city search is used, TimePulse queries Open-Meteo (`api.open-meteo.com` / `geocoding-api.open-meteo.com`) using only the selected city coordinates or search query, with no account or API key. Live Weather is on by default. When it is off, TimePulse goes online only for a city search or a manual weather refresh. See the full [privacy policy](docs/store/privacy-policy.md).
- **Local storage:** Settings (`timepulse-settings.json`) and weather cache (`timepulse-weather-cache.json`) stay portably beside the executable and can be removed completely by deleting those files.

## 4. License & Clean Removal

- Licensed under the [MIT License](LICENSE).
- **Installation & Removal:** Standalone portable executable with no installer or background service. To uninstall cleanly, turn off *Start with Windows* in Settings (if enabled), quit the app from the tray, and delete `TimePulse.exe` and its `timepulse-*.json` files.
