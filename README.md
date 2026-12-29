# TimePulse

Lightweight native Windows 11 floating **world clocks, live weather & productivity timer** widget — built as the fourth design-matched sibling alongside [**AudioRoute**](https://github.com/arpkan/audio-route), [**CamTune**](https://github.com/arpkan/cam-tune), and [**CalQuick**](https://github.com/arpkan/cal-quick).

## Highlights

- **3 Space-Optimized World Clocks + Live Weather:** Pick any 3 cities/time zones with tabular numerals, relative hour offsets (`Local`, `+6h`, `−9h`), `+1d`/`−1d` day-crossing pills, and live **Open-Meteo** weather (zero API key, day/night vector glyphs, clickable `°C ↔ °F` toggle, feels-like/high/low hover tooltips, offline `weather-cache.json` fallback). Switchable between **3-Col Grid** and **3-Row Strip**.
- **Prominent `96×96 DIP` Proportionally Scaled Visual Timer Dial:** Bold circular countdown ring with centered tabular digits that smoothly RGB-interpolates purely by remaining percentage (**Emerald `100%–55%` → Cyan `38%` → Amber `22%` → Coral/Red `≤8%`**) with a duration-scaled final-5% pulse (`3–15 s`) — so short timers like `1m` glide smoothly from Emerald just like a `15m` or `60m` session.
- **1-Tap Productivity Timer Presets & Custom Creator:** Ships with `5m Break`, `15m Sprint`, `25m Focus` (4× Pomodoro), and `45m Deep`, plus a zero-shift `+ New` creator supporting custom min/sec, Pomodoro break cycles, 8-color dots, and synthesized in-memory PCM completion chimes (`Chime`, `Bell`, `Pulse`, `Off`).
- **Single-Card Focus & Locked-Height Settings:** Clean 3-button AudioRoute-parity header (`Pin`, smooth 8-tooth Fluent `Settings` gear, `Hide to Tray`), strict `ΔH = 0 px` scrollable Settings with a sticky `← Back` bar, free 2-axis resizing (`340–760 px`), multi-monitor physical-pixel positioning, per-monitor scaling (`85%–160%`), and global hotkey `Ctrl+Alt+T`.
- **Native Windows 11 ARM64 & x64:** Single-file self-contained C# + WPF (.NET 8) executable with zero third-party NuGet dependencies and zero Electron/WebView overhead.

## Documentation

- [Technical Specification v1.4](docs/time-pulse-spec-v1.html)
- [Interactive UI Design Doc v1.4](docs/time-pulse-ui-v1.html)

## Building from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows 11:

```powershell
# Build both native ARM64 and x64 standalone executables into dist/
./build.ps1 -Arch all

# Run built-in headless self-test suite
.\dist\TimePulse-win-x64.exe --selftest
```

## Widget Suite Hotkeys

| Widget | Global Hotkey | Role |
| --- | --- | --- |
| **AudioRoute** | `Ctrl+Alt+M` | Per-app volume mixer & output router |
| **CamTune** | `Ctrl+Alt+N` | Webcam framing, exposure & color presets |
| **CalQuick** | `Ctrl+Alt+K` | Floating month calendar & quick-add sync |
| **TimePulse** | `Ctrl+Alt+T` | 3-zone world clocks, weather & visual timer |

## License

MIT — see [LICENSE](LICENSE).
