# Code Signing Policy — TimePulse

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## 1. Scope & Signed Artifacts

This policy applies to **TimePulse**, an open-source Windows 11 world clock, optional weather, and visual timer desktop utility (part of the [SnapDeck](https://github.com/arpkan/snap-deck) suite).

- **Signed binaries:** Official tagged release builds (`v*.*.*`) produced automatically by public GitHub Actions CI workflows from this repository (`TimePulse-win-arm64.exe`, `TimePulse-win-x64.exe`, `TimePulse.Module-win-arm64.dll`, `TimePulse.Module-win-x64.dll`).
- **Not signed:** Local developer builds, pull-request preview builds, untagged commits, or third-party binaries not built from this repository's source tree.
- **Certificate publisher:** Signed binaries display **SignPath Foundation** as the digital signature publisher.

## 2. Team Roles & Release Approval

This project is maintained by a solo developer. Multi-Factor Authentication (MFA) is enforced on both GitHub and SignPath accounts.

| Role | Member | Responsibility |
|---|---|---|
| **Author / Committer** | `@arpkan` | Writes and commits open-source code to the public repository. |
| **Reviewer** | `@arpkan` | Reviews all changes and external pull requests before merging to `main`. |
| **Approver** | `@arpkan` | Verifies the tagged GitHub Actions build artifact and manually approves each signing request in SignPath before publication. |

## 3. Privacy Policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- **No telemetry or analytics:** TimePulse collects zero usage metrics, crash reports, or personal data.
- **Optional weather & city search:** When Live Weather or online city search is used, TimePulse queries Open-Meteo (`api.open-meteo.com` / `geocoding-api.open-meteo.com`) using only the selected city coordinates or search query, with no account or API key. Turning off Live Weather keeps TimePulse 100% offline.
- **Local storage:** Settings (`timepulse-settings.json`) and weather cache (`timepulse-weather-cache.json`) stay portably beside the executable and can be removed completely by deleting those files.

## 4. License & Clean Removal

- Licensed under the [MIT License](LICENSE).
- **Installation & Removal:** Standalone portable executable with no installer or background service. To uninstall cleanly, turn off *Start with Windows* in Settings (if enabled), quit the app from the tray, and delete `TimePulse.exe` and its `timepulse-*.json` files.
