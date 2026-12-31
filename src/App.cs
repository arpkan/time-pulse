using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;

namespace TimePulse
{
    public static class Program
    {
        private const string MutexName = @"Local\TimePulse_Net8_SingleInstance_Mutex";
        private const string ShowEventName = @"Local\TimePulse_Net8_ShowWindow_Event";
        private const string ExitEventName = @"Local\TimePulse_Net8_Exit_Event";

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = RunSelfTests();
                return;
            }

            using var mutex = new Mutex(true, MutexName, out bool createdNew);
            if (!createdNew)
            {
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(ShowEventName);
                    ev.Set();
                }
                catch { }
                return;
            }

            using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            using var exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);

            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };

            var window = new MainWindow();

            var watcher = new Thread(() =>
            {
                var handles = new WaitHandle[] { showEvent, exitEvent };
                while (true)
                {
                    int idx = WaitHandle.WaitAny(handles);
                    if (app.Dispatcher.HasShutdownStarted) break;
                    if (idx == 0)
                        app.Dispatcher.BeginInvoke(() => window.BringToFront());
                    else if (idx == 1)
                    {
                        app.Dispatcher.BeginInvoke(() =>
                        {
                            window.PrepareShutdown();
                            app.Shutdown();
                        });
                        break;
                    }
                }
            })
            {
                IsBackground = true
            };
            watcher.Start();

            app.SessionEnding += (_, _) => window.PrepareShutdown();
            if (window.ShouldStartMinimized)
            {
                window.StartHiddenInTray();
                app.Run();
            }
            else
            {
                window.Show();
                app.Run(window);
            }
        }

        private static int RunSelfTests()
        {
            var sb = new StringBuilder();
            int failures = 0;

            void Check(bool cond, string name)
            {
                sb.AppendLine($"{(cond ? "PASS" : "FAIL")} - {name}");
                if (!cond) failures++;
            }

            // 1. Time zone offsets & day-crossing badge
            var utcSample = new DateTimeOffset(2026, 12, 29, 18, 30, 0, TimeSpan.Zero); // 19:30 Berlin, 01:30+1d Bangkok, 10:30 SF
            var ber = new TimeZoneSlot { Id = "z1", IanaId = "Europe/Berlin", WindowsTimeZoneId = "W. Europe Standard Time", Alias = "Berlin", Code = "BER", IsHomeReference = true };
            var bkk = new TimeZoneSlot { Id = "z2", IanaId = "Asia/Bangkok", WindowsTimeZoneId = "SE Asia Standard Time", Alias = "Bangkok", Code = "BKK" };
            var sfo = new TimeZoneSlot { Id = "z3", IanaId = "America/Los_Angeles", WindowsTimeZoneId = "Pacific Standard Time", Alias = "San Fran", Code = "SFO" };

            var (berOff, berDay) = WorldClockService.ComputeRelativeOffset(utcSample, ber, ber);
            var (bkkOff, bkkDay) = WorldClockService.ComputeRelativeOffset(utcSample, bkk, ber);
            var (sfoOff, sfoDay) = WorldClockService.ComputeRelativeOffset(utcSample, sfo, ber);
            Check(berOff == "Local" && berDay == "", "Home zone resolves as Local with empty day badge");
            Check(bkkOff == "+6h" && bkkDay == "+1d", "Bangkok vs Berlin at 18:30 UTC shows +6h and +1d");
            Check(sfoOff == "\u22129h" && sfoDay == "", "San Fran vs Berlin in winter shows −9h same day");

            // 2. Offline city search
            var offlineHits = WorldClockService.SearchOffline("tokyo");
            Check(offlineHits.Count >= 1 && offlineHits[0].City == "Tokyo" && offlineHits[0].Latitude.HasValue, "Offline city catalog finds Tokyo with coordinates");

            // 3. WMO weather mapping & temperature conversion
            Check(WeatherService.MapWmoCode(0).Kind == WeatherConditionKind.Clear, "WMO 0 maps to Clear");
            Check(WeatherService.MapWmoCode(61).Kind == WeatherConditionKind.Rain, "WMO 61 maps to Rain");
            Check(WeatherService.MapWmoCode(73).Kind == WeatherConditionKind.Snow, "WMO 73 maps to Snow");
            Check(WeatherService.MapWmoCode(95).Kind == WeatherConditionKind.Storm, "WMO 95 maps to Storm");
            Check(WeatherService.ConvertTemp(0, "F") == 32 && WeatherService.ConvertTemp(25, "F") == 77, "Celsius to Fahrenheit conversion accurate");

            // 4. Open-Meteo single & batched JSON parsing
            string singleJson = "{\"current\":{\"temperature_2m\":2.4,\"apparent_temperature\":-1.2,\"weather_code\":2,\"is_day\":1},\"daily\":{\"temperature_2m_max\":[4.1],\"temperature_2m_min\":[-2.0]}}";
            var singleRes = WeatherService.ParseForecastJson(singleJson, new[] { "52.52,13.41" }, utcSample);
            Check(singleRes.Count == 1 && Math.Abs(singleRes[0].TemperatureC - 2.4) < 0.01 && singleRes[0].WmoCode == 2, "Open-Meteo single object JSON parses cleanly");

            string batchJson = "[" + singleJson + ",{\"current\":{\"temperature_2m\":31.0,\"apparent_temperature\":34.5,\"weather_code\":0,\"is_day\":0},\"daily\":{\"temperature_2m_max\":[33.0],\"temperature_2m_min\":[24.0]}}]";
            var batchRes = WeatherService.ParseForecastJson(batchJson, new[] { "52.52,13.41", "13.76,100.50" }, utcSample);
            Check(batchRes.Count == 2 && Math.Abs(batchRes[1].TemperatureC - 31.0) < 0.01 && !batchRes[1].IsDay, "Open-Meteo batched array JSON parses cleanly");

            // 5. v1.4 proportional color scaling on a short 1-minute (60 s) timer (NO fixed 60s red cutoff!)
            var quick1m = new TimerPreset { Id = "quick1m", Name = "1m Quick", DurationSeconds = 60 };
            var engine = new TimerEngine(quick1m);
            var t0 = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
            engine.LoadPreset(quick1m, autoStart: true, utcNow: t0);

            var snapStart = engine.GetSnapshot(t0);
            var colStart = TimerEngine.EvaluateVisualColor(snapStart, isLight: false);
            Check(colStart.R == 0x6E && colStart.G == 0xE7 && colStart.B == 0xB7 && !colStart.Pulse,
                "1m (60s) timer starts cleanly in Emerald (#6EE7B7) without pulsing");

            var snapMid = engine.GetSnapshot(t0.AddSeconds(37)); // 23s left (~38.3%) -> near Cyan
            var colMid = TimerEngine.EvaluateVisualColor(snapMid, isLight: false);
            Check(colMid.B > 240 && colMid.G > 200 && !colMid.Pulse,
                "1m timer blends smoothly to Cyan around 38% remaining");

            var snapAmber = engine.GetSnapshot(t0.AddSeconds(47)); // 13s left (~21.7%) -> Amber
            var colAmber = TimerEngine.EvaluateVisualColor(snapAmber, isLight: false);
            Check(colAmber.R > 240 && colAmber.G > 180 && colAmber.B < 60 && !colAmber.Pulse,
                "1m timer blends smoothly to Amber around 22% remaining");

            var snapFinal = engine.GetSnapshot(t0.AddSeconds(57)); // 3s left (5%) -> Coral/Red + scaled pulse (3s)
            var colFinal = TimerEngine.EvaluateVisualColor(snapFinal, isLight: false);
            Check(colFinal.R == 0xF8 && colFinal.G == 0x71 && colFinal.B == 0x71 && colFinal.Pulse,
                "1m timer reaches Coral/Red (#F87171) and pulses only in its final 3 seconds");

            Check(TimerEngine.ComputePulseThresholdSeconds(60) == 3 && TimerEngine.ComputePulseThresholdSeconds(900) == 15,
                "Scaled final-5% pulse clamps cleanly (3s for 1m, 15s for 15m)");

            // 6. Drift-free completion & overtime
            engine.Tick(t0.AddSeconds(61));
            var snapDone = engine.GetSnapshot(t0.AddSeconds(66));
            Check(snapDone.Status == TimerStatus.Done && snapDone.RemainingSeconds == 0 && snapDone.OvertimeSeconds == 5,
                "Drift-free timer transitions to Done and tracks overtime accurately");

            // 7. PCM WAV header integrity across all chime modes & safe Stop()
            byte[] wav = ChimeSynthesizer.GenerateWav("Chime");
            byte[] wavBell = ChimeSynthesizer.GenerateWav("Bell");
            byte[] wavPulse = ChimeSynthesizer.GenerateWav("Pulse");
            ChimeSynthesizer.Stop();
            bool wavOk = wav.Length > 44 && wavBell.Length > 44 && wavPulse.Length > 44
                && wav[0] == (byte)'R' && wav[1] == (byte)'I' && wav[2] == (byte)'F' && wav[3] == (byte)'F'
                && wav[8] == (byte)'W' && wav[9] == (byte)'A' && wav[10] == (byte)'V' && wav[11] == (byte)'E';
            Check(wavOk, "ChimeSynthesizer produces valid RIFF/WAVE PCM buffers (Chime/Bell/Pulse) and stops safely");

            // 7b. Midnight day-rollover zone signature detection (Bangkok crosses midnight at 17:00 UTC)
            var zones = new List<TimeZoneSlot> { ber, bkk, sfo };
            string sigBefore = MainWindow.ComputeZoneMetaSignature(new DateTimeOffset(2026, 12, 29, 16, 59, 0, TimeSpan.Zero), zones);
            string sigAfter = MainWindow.ComputeZoneMetaSignature(new DateTimeOffset(2026, 12, 29, 17, 1, 0, TimeSpan.Zero), zones);
            Check(!string.Equals(sigBefore, sigAfter, StringComparison.Ordinal) && sigAfter.Contains("+1d"),
                "Zone metadata signature detects Bangkok midnight rollover (+1d)");

            // 7c. StartMinimized & LastWindowVisible startup visibility truth table
            bool visOk = MainWindow.ComputeShouldStartMinimized(startMinimized: true, lastWindowVisible: true)
                      && MainWindow.ComputeShouldStartMinimized(startMinimized: true, lastWindowVisible: false)
                      && !MainWindow.ComputeShouldStartMinimized(startMinimized: false, lastWindowVisible: true)
                      && MainWindow.ComputeShouldStartMinimized(startMinimized: false, lastWindowVisible: false);
            Check(visOk, "StartMinimized & LastWindowVisible startup visibility logic matches suite contract");

            // 7d. Storage paths: beside the portable exe, or the package's own folder when run from the MSIX
            string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            string expectedDir = PackagedApp.IsPackaged ? PackagedApp.LocalStateDirFor(PackagedApp.FamilyName!) : exeDir;
            bool portableOk = string.Equals(SettingsManager.ActiveDataDir, expectedDir, StringComparison.OrdinalIgnoreCase)
                           && string.Equals(Path.GetFileName(SettingsManager.ActiveSettingsPath), "timepulse-settings.json", StringComparison.Ordinal)
                           && string.Equals(Path.GetFileName(SettingsManager.ActiveWeatherCachePath), "timepulse-weather-cache.json", StringComparison.Ordinal);
            Check(portableOk, PackagedApp.IsPackaged
                ? "Packaged timepulse-* storage paths resolve to the package LocalState folder"
                : "Pure-portable timepulse-* storage paths resolve beside exe");

            // 7e. Storage precedence: SnapDeck folder, then MSIX package folder, then beside exe
            string packagedDir = SettingsManager.ResolveDataDir(null, "Test.App_abc123");
            bool precedenceOk = SettingsManager.ResolveDataDir(@"C:\Host", "Test.App_abc123") == @"C:\Host"
                             && packagedDir.EndsWith(@"\Packages\Test.App_abc123\LocalState", StringComparison.OrdinalIgnoreCase)
                             && string.Equals(SettingsManager.ResolveDataDir(null, null), exeDir, StringComparison.OrdinalIgnoreCase);
            Check(precedenceOk, "Storage folder precedence is host, then package, then beside exe");

            // 7f. "Start with Windows" can be read; when packaged this proves the manifest task and interop work
            var startupState = PackagedApp.GetStartupState();
            Check(PackagedApp.IsPackaged == (startupState != PackagedStartupState.Unavailable),
                $"Startup task is reachable only when packaged ({startupState})");

            // 8. SettingsManager.Normalize invariants
            var badSettings = new WidgetSettings
            {
                WidthDip = 9999,
                CustomHeightDip = 50,
                ClockLayout = "bogus",
                TemperatureUnit = "K",
                LastWindowVisible = false,
                TimeZones = new List<TimeZoneSlot>(),
                TimerPresets = new List<TimerPreset>()
            };
            SettingsManager.Normalize(badSettings);
            var deepPreset = badSettings.TimerPresets.Find(p => p.Id == "deep45");
            Check(badSettings.WidthDip == 760.0 && badSettings.CustomHeightDip == null
                  && badSettings.ClockLayout == "Grid" && badSettings.TemperatureUnit == "C"
                  && !badSettings.LastWindowVisible
                  && badSettings.TimeZones.Count == 3 && badSettings.TimerPresets.Count == 4
                  && deepPreset != null && deepPreset.BreakSeconds == 600 && deepPreset.Cycles == 2,
                "SettingsManager.Normalize enforces bounds, preserves LastWindowVisible, 3 zones, and 4 default presets");

            // 9. Live WPF Settings locked-height & outer ScrollBar layout verification
            var (uiFailures, uiReport) = MainWindow.RunWpfLayoutSelfTest();
            sb.Append(uiReport);
            failures += uiFailures;

            sb.AppendLine($"TOTAL FAILURES: {failures}");
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "timepulse-selftest.txt"), sb.ToString());
            }
            catch { }

            return failures == 0 ? 0 : 1;
        }
    }
}
