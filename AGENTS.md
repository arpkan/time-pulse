# TimePulse — Agent & Developer Guide

TimePulse is the fourth sibling in the Windows 11 native Fluent floating widget suite (**AudioRoute**, **CamTune**, **CalQuick**, **TimePulse**).

## Authoritative Docs
- **Technical Specification (v1.5):** `docs/time-pulse-spec-v1.html`
- **Interactive UI Design Doc (v1.5):** `docs/time-pulse-ui-v1.html`

## Architecture Invariants
- **Stack:** C# + WPF on **.NET 8** (`net8.0-windows`, `UseWPF` + `UseWindowsForms`, `PerMonitorV2`), **zero third-party NuGet packages**.
- **Native Single-File Builds:** `win-arm64` (PE `0xAA64`) and `win-x64` via `./build.ps1 -Arch all`.
- **Single-Card Layout:** No side drawers. Header uses exactly 3 right-aligned `32×32 DIP` AudioRoute-parity buttons (`Pin`, smooth 8-tooth rounded Fluent `Settings` gear, `Hide to Tray`).
- **Strict Locked-Height Settings (`DeltaH = 0 px`):** Opening Settings captures and locks `_mainCard.Height` to the main card height inside the shared outer slim vertical `ScrollViewer` (matching AudioRoute, CamTune, and CalQuick) and blocks unintended maximize.
- **Floating Overlay Popovers (`DeltaY = 0 px`):** Zone Picker, Create/Edit Preset, and 8-Color Swatch pickers render in scrollable cards inside Layer 20 (`_overlayScrim`) in `_mainCard`.
- **Proportional Timer Color Interpolation:** Driven strictly by remaining ratio `r = RemainingSec / TotalSec` (`100%–55%` Emerald → `38%` Cyan → `22%` Amber → `≤8%` Coral/Red), with NO fixed 60-second red cutoff, and scaled pulse `Clamp(Round(TotalSec * 0.05), 3, 15)`.
- **Zero-API-Key Weather:** Serialized Open-Meteo Forecast (batched multi-coordinate) + optional Geocoding REST APIs, offline-first 60+ city catalog, `timepulse-weather-cache.json` fallback. The "Weather data by Open-Meteo.com" link must stay visible wherever weather is shown (CC BY 4.0).
- **Startup Visibility & Global Hotkey:** `StartMinimized || !LastWindowVisible` starts silently in tray with a pre-initialized HWND so `Ctrl+Alt+T` (Show / Hide) works immediately.

- **Three Ways To Run:** portable exe (files beside the exe), SnapDeck module (host-supplied folder) and MSIX package for the Microsoft Store (package `LocalState` folder, `windows.startupTask` instead of the Run key). `src/PackagedApp.cs` holds everything that differs in a package; check `PackagedApp.IsPackaged`, never the exe path. `PackagedApp.StartupTaskId` must match `TaskId` in `packaging/AppxManifest.template.xml`.

## Build & Self-Test (33 Checks)
```powershell
./build.ps1 -Arch all
Start-Process .\dist\TimePulse-win-x64.exe -ArgumentList '--selftest' -Wait -PassThru
```

## Microsoft Store Package
`./build-msix.ps1` builds unsigned MSIX packages (arm64, x64) and a bundle into `dist/msix/`; `-LocalTest` builds copies that can be installed for testing without a certificate. `packaging/store-identity.json` holds the exact values from Partner Center > Product identity; never change or guess them. Drafts for the listing and privacy policy are in `docs/store/`.
