<div align="center">

<img src="assets/timepulse.png" alt="TimePulse Icon" width="76" />

# TimePulse

**A lightweight, native Windows 11 floating widget for 3 customizable world clocks with live weather and a proportionally color-scaled visual productivity timer.**

Built as a design-matched sibling app to [**AudioRoute**](https://github.com/arpkan/audio-route), [**CamTune**](https://github.com/arpkan/cam-tune), and [**CalQuick**](https://github.com/arpkan/cal-quick) with **C# + WPF on .NET 8** using native **`TimeZoneInfo` + zero-API-key Open-Meteo REST + drift-free UTC countdown + Win32 `winmm.dll` PCM chimes** — zero third-party NuGet dependencies, compiled natively for both **ARM64** and **x64**.

[![Build & Release](https://github.com/arpkan/time-pulse/actions/workflows/build-and-release.yml/badge.svg)](https://github.com/arpkan/time-pulse/actions/workflows/build-and-release.yml)
[![Latest Release](https://img.shields.io/github/v/release/arpkan/time-pulse?label=release&color=0078d4)](https://github.com/arpkan/time-pulse/releases)
![Platform](https://img.shields.io/badge/Windows%2011-ARM64%20%7C%20x64-0078d4)
![Stack](https://img.shields.io/badge/.NET%208-C%23%20%2F%20WPF-512bd4)
[![License: MIT](https://img.shields.io/badge/license-MIT-2ea44f)](LICENSE)

</div>

---

## Preview

<table>
  <tr>
    <td align="center" width="50%">
      <img src="assets/timepulse-dark.png" alt="TimePulse Dark Mode — 3-Col Grid and 96x96 Visual Timer Dial" width="320" />
      <br />
      <sub><strong>Dark Mode (3-Col Grid)</strong> — Space-optimized world clocks with clickable <code>°C/°F</code> weather chips, live header countdown pill, and prominent <code>96×96</code> Emerald timer dial</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/timepulse-light.png" alt="TimePulse Light Mode — 3-Row Strip and Amber Wrap-Up Timer" width="320" />
      <br />
      <sub><strong>Light Mode (3-Row Strip)</strong> — Live Windows 11 theme sync, expanded city &amp; weather condition rows, and proportional Amber wrap-up dial</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="assets/timepulse-settings.png" alt="TimePulse Locked-Height Scrollable Settings" width="320" />
      <br />
      <sub><strong>Locked-Height Settings (<code>ΔH = 0 px</code>)</strong> — Shared outer slim Fluent scrollbar that never expands the floating card</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/timepulse-preset.png" alt="TimePulse Floating Preset Creator Popover" width="320" />
      <br />
      <sub><strong>Floating Overlay Popovers (<code>ΔY = 0 px</code>)</strong> — Create custom 1-tap presets (<code>1m</code>–<code>180m</code>, Pomodoro cycles, 8-color dots) over a click-away scrim</sub>
    </td>
  </tr>
</table>

---

## What It Solves

- **3 Space-Optimized World Clocks + Live Weather:** Glance at any 3 cities/time zones with tabular numerals, relative hour offsets (`Local`, `+6h`, `−9h`), `+1d`/`−1d` day-crossing badges, and live zero-API-key **Open-Meteo** weather (day/night vector glyphs, clickable `°C ↔ °F` chips, feels-like/high/low hover tooltips, offline `timepulse-weather-cache.json` fallback, and an Open-Meteo credit link). Switch instantly between **3-Col Grid** and **3-Row Strip**.
- **Prominent `96×96` Proportionally Scaled Visual Timer Circle:** A bold radial countdown dial with centered tabular digits starts and pauses the timer with one click, beside quick controls (`−1m`, `+1m`, `↺`, `+ New`) and 1-tap presets (`5m Break`, `15m Sprint`, `25m Focus` [4× Pomodoro], `45m Deep`). Ring, inner glow, header pill, and tray badge glide smoothly through **Emerald → Cyan → Amber → Coral/Red** purely by remaining percentage — so even a short `1m` timer starts fresh in Emerald.
- **Single-Card Focus & Suite Ergonomics:** Zero side drawers, clean 3-button AudioRoute-parity header (`Pin`, smooth 8-tooth rounded Fluent `Settings` gear, `Hide to Tray`), strict locked-height scrollable Settings (`ΔH = 0 px`), free 2-axis resizing (`340–760 px`), multi-monitor physical-pixel positioning, per-monitor scaling (`85%–160%`), and global hotkey `Ctrl+Alt+T`.

---

## Proportional Visual Timer Progression

Color transitions interpolate continuously in RGB strictly by remaining percentage `r = RemainingSec / TotalSec` (with a scaled final-5% pulse clamped to `3–15 s`), so short timers and long sprints share identical visual rhythm:

| Remaining Ratio `r` | RGB Anchor (Dark / Light) | `1m` (60 s) Example | `15m` (900 s) Example |
| --- | --- | --- | --- |
| **`100% → 55%`** | **Emerald** (`#6EE7B7` / `#0F7B4C`) | `01:00 → 00:33` | `15:00 → 08:15` |
| **`55% → 38%`** | Smooth blend → **Cyan** (`#60CDFF` / `#0067C0`) | `00:33 → 00:23` | `08:15 → 05:42` |
| **`38% → 22%`** | Smooth blend → **Amber** (`#FBBF24` / `#B45309`) | `00:23 → 00:13` | `05:42 → 03:18` |
| **`22% → 8%`** | Smooth blend → **Coral/Red** (`#F87171` / `#C42B1C`) | `00:13 → 00:05` | `03:18 → 01:12` |
| **`≤ 8%`** | **Coral/Red** + scaled final-5% pulse (`3–15 s`) | `00:05 → 00:00` (pulse last `3 s`) | `01:12 → 00:00` (pulse last `15 s`) |

---

## Engineering Highlights

| Area | Implementation |
| --- | --- |
| **Offline-First World Clocks** | Native .NET 8 `TimeZoneInfo` (automatic Windows DST + `TryConvertIanaIdToWindowsId`) paired with a built-in 60+ global city catalog (with pre-mapped coordinates) and full system time zone search — 100% functional offline. |
| **Zero-API-Key Live Weather** | Batched single-request **Open-Meteo Forecast API** + debounced optional **Open-Meteo Geocoding API** for unlisted cities via `HttpClient` + `System.Text.Json`, WMO vector glyphs, 30-min refresh, and `timepulse-weather-cache.json` offline fallback. |
| **Drift-Free Proportional Timer Engine** | Tracks `TargetEndUtc = DateTimeOffset.UtcNow.Add(Remaining)` across pause/resume, `+1m`/`+5m` extension, Pomodoro Focus/Break phases, overtime, and Windows sleep/wake, with continuous RGB color interpolation on every tick. |
| **Zero-Dependency PCM Chimes** | `ChimeSynthesizer.cs` generates 16-bit 44.1 kHz RIFF/WAVE chimes (`Chime`, `Bell`, `Pulse`) in memory and plays asynchronously via Win32 `winmm.dll` (`PlaySound`) — zero bundled audio files or NuGet packages. |
| **Locked-Height Settings & Floating Popovers** | Strict Z-ordered overlay layers inside `_mainCard` (`ΔH = 0 px` Settings with shared outer slim Fluent scrollbar; `ΔY = 0 px` scrollable click-away scrim popovers for City Picker, Preset Creator, and 8-Color Swatches). |
| **Native ARM64 & x64 Single-File Builds** | Cross-compiles self-contained standalone executables for both `win-arm64` (`PE 0xAA64`, zero Prism emulation) and `win-x64` (`PE 0x8664`) via `build.ps1` and GitHub Actions CI/CD with automated `--selftest` verification and SHA-256 checksums. |
| **Windows 11 Suite Parity** | Shared Fluent Layered Glass app/header/tray icons, live Windows 11 Dark/Light theme sync (`AppsUseLightTheme`), **Start Minimized to Tray** / last-visibility restore, semantic hover/press overlays, `KeyboardFocusStyle`, Win32 `GetCursorPos` + `SetWindowPos` 2-axis resizing (`340–760 px`), per-monitor scaling (`85%–160%`), tri-state tray icons, and global hotkey `Ctrl+Alt+T`. |

---

## Architecture

```mermaid
flowchart LR
    UI["MainWindow (WPF STA)<br/>3 Clocks · 96×96 Dial · Locked Settings"]
    Clock["WorldClockService<br/>.NET TimeZoneInfo · 60+ Offline Cities"]
    Weather["WeatherService (HttpClient)<br/>Open-Meteo REST · WMO Map · Cache"]
    Timer["TimerEngine &amp; ChimeSynth<br/>UTC Target · Proportional RGB · winmm"]
    Sys["System Integration<br/>Tri-State Tray · Ctrl+Alt+T · SettingsManager"]

    UI --> Clock
    UI <--> Weather
    UI <--> Timer
    UI <--> Sys
```

---

## Quick Start

### Option 1: Download Prebuilt Executable (Zero Install)
Grab the latest standalone binary from [**GitHub Releases**](https://github.com/arpkan/time-pulse/releases):
- **`TimePulse-win-arm64.exe`** — Native Windows 11 ARM64 (Snapdragon / Copilot+ PCs)
- **`TimePulse-win-x64.exe`** — Native Windows 11 x64 (Intel / AMD PCs)

No installer, admin rights, or .NET runtime required — double-click to launch. Settings (`timepulse-settings.json`) and offline weather cache (`timepulse-weather-cache.json`) save purely portably right beside the executable.

**Uninstall:** Turn off *Start with Windows* in Settings (if enabled), quit TimePulse from the tray icon, and delete `TimePulse.exe` and its `timepulse-*.json` files.

### Option 2: Build from Source
Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows 11:

```powershell
# Build both native ARM64 and x64 standalone executables into dist/
./build.ps1 -Arch all

# Run built-in headless self-test suite
Start-Process .\dist\TimePulse-win-x64.exe -ArgumentList '--selftest' -Wait -PassThru
Get-Content "$env:TEMP\timepulse-selftest.txt"
```

To build the Microsoft Store (MSIX) packages, also install the Windows SDK and run `./build-msix.ps1`. In that version, settings are stored in the app's private Windows data folder instead of beside the exe.

### Option 3: Run It Inside SnapDeck
[**SnapDeck**](https://github.com/arpkan/snap-deck) hosts the whole suite in one edge rail and drawer. Click **`+`** on its rail and install TimePulse from the Module Catalog, or drop `TimePulse.Module.dll` from the [latest release](https://github.com/arpkan/time-pulse/releases/latest) into SnapDeck's `modules\` folder.

> **Quick Controls:** Press **`Ctrl+Alt+T`** anywhere to show/hide TimePulse, **click the dial** or press **`Space`** to start or pause the timer, **`Ctrl+R`** to reset, **`Ctrl +` / `Ctrl -` / `Ctrl 0`** to scale per monitor, **click any temperature chip** to toggle `°C ↔ °F`, **right-click any preset chip** to edit, or **double-click** the bottom/corner resize grip to reset height to Auto-fit.

---

## Project Structure & Documentation

```text
time-pulse/
├── TimePulse.csproj                        # .NET 8 WPF multi-RID project (win-arm64; win-x64)
├── TimePulse.Module.csproj                # Same source, built as a SnapDeck module
├── module/                                # TimePulseSnapModule.cs: adapter for SnapDeck
├── build.ps1                               # Native ARM64 / x64 single-file build script
├── build-msix.ps1                          # Microsoft Store (MSIX) package build script
├── packaging/                              # MSIX manifest template, Store identity and logo generator
├── .github/workflows/build-and-release.yml # Automated CI build, --selftest & GitHub Release + SHA-256
├── assets/                                 # Fluent Layered Glass app/tray icons & preview screenshots
├── src/
│   ├── App.cs                              # Single-instance mutex, wakeup event & --selftest
│   ├── ChimeSynthesizer.cs                 # In-memory 16-bit PCM WAV chimes via winmm.dll PlaySound
│   ├── HotkeyManager.cs                    # Win32 global hotkey (Ctrl+Alt+T show/hide)
│   ├── MainWindow.cs                       # Single-card UI, 96×96 dial, locked Settings & floating popovers
│   ├── Models.cs                           # Time zone, weather, preset, timer & settings models
│   ├── PackagedApp.cs                      # MSIX-only behavior: data folder & startup task
│   ├── SettingsManager.cs                  # Atomic portable timepulse-settings.json & Windows Startup key
│   ├── ThemePalette.cs                     # Suite-unified Dark/Light palettes, scrim & 8-color swatches
│   ├── TimerEngine.cs                      # Drift-free UTC countdown & proportional RGB interpolation
│   ├── TrayIconManager.cs                  # Cached tri-state NotifyIcon & quick-start context menu
│   ├── WeatherService.cs                   # Zero-API-key Open-Meteo Forecast/Geocoding client & cache
│   └── WorldClockService.cs                # Built-in 60+ city catalog, TimeZoneInfo & offset/day-delta math
└── docs/
    ├── time-pulse-spec-v1.html             # Full architecture & UX specification
    ├── time-pulse-ui-v1.html               # Interactive browser-based UI design doc
    └── store/                              # Drafts: Microsoft Store listing & privacy policy
```

### Companion Apps
- [**SnapDeck**](https://github.com/arpkan/snap-deck) (`Ctrl+Alt+D`) — Host app that shows all four widgets together in one edge rail and drawer, with pop-out windows and saved dashboard layouts.
- [**AudioRoute**](https://github.com/arpkan/audio-route) (`Ctrl+Alt+M`) — Floating widget for 1-tap system audio switching and isolated per-app speaker & mic routing.
- [**CamTune**](https://github.com/arpkan/cam-tune) (`Ctrl+Alt+N`) — Floating widget for live webcam control (focus, exposure, white balance, presets, auto-restore, and side-docked live preview).
- [**CalQuick**](https://github.com/arpkan/cal-quick) (`Ctrl+Alt+K`) — Floating month calendar widget with natural-text quick-add, side-docked Day Agenda, Outlook/Google sync, and Public Holidays / `.ics` feeds.

---

## Code Signing & Verification

Official release binaries are built automatically from tagged commits by public GitHub Actions workflows and are currently **unsigned**. On first run, Windows SmartScreen may show an *"Unknown publisher"* warning (choose *More info → Run anyway* only if you downloaded from the official releases page).

Every release from v1.3.0 on includes `SHA256SUMS.txt` and signed [GitHub Artifact Attestations](https://docs.github.com/en/actions/security-guides/using-artifact-attestations-to-establish-provenance-for-builds) (SLSA build provenance):

```powershell
# Verify build provenance with GitHub CLI
gh attestation verify TimePulse-win-x64.exe --repo arpkan/time-pulse
```

See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md) for verification details, release approval roles, and privacy policy.

---

## License

Released under the [MIT License](LICENSE).
