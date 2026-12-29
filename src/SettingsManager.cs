using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace TimePulse
{
    public static class SettingsManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRunName = "TimePulse";

        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static string PortableDir =>
            Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

        private static string FallbackDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimePulse");

        private static string? _activeDir;
        public static string ActiveDataDir => _activeDir ??= IsDirectoryWritable(PortableDir)
            ? PortableDir
            : FallbackDir;

        public static string ActiveSettingsPath => Path.Combine(ActiveDataDir, "timepulse-settings.json");
        public static string FallbackSettingsPath => Path.Combine(FallbackDir, "timepulse-settings.json");
        public static string ActiveWeatherCachePath => Path.Combine(ActiveDataDir, "timepulse-weather-cache.json");

        private static bool IsDirectoryWritable(string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) return false;
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".tp_write_probe_" + Environment.ProcessId + ".tmp");
                using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static WidgetSettings Load()
        {
            try
            {
                WidgetSettings? settings = TryReadSettingsFile(ActiveSettingsPath);

                // Migrate legacy portable settings.json only if it actually belongs to TimePulse
                if (settings == null)
                {
                    string legacyPath = Path.Combine(ActiveDataDir, "settings.json");
                    if (File.Exists(legacyPath))
                    {
                        string raw = File.ReadAllText(legacyPath);
                        if (raw.Contains("\"TimeZones\"", StringComparison.OrdinalIgnoreCase) &&
                            raw.Contains("\"TimerPresets\"", StringComparison.OrdinalIgnoreCase))
                        {
                            settings = JsonSerializer.Deserialize<WidgetSettings>(raw, JsonOptions);
                        }
                    }
                }

                // Fall back to %APPDATA%\TimePulse so newly downloaded binaries in another folder retain position & presets
                if (settings == null && !string.Equals(ActiveSettingsPath, FallbackSettingsPath, StringComparison.OrdinalIgnoreCase))
                {
                    settings = TryReadSettingsFile(FallbackSettingsPath);
                }

                settings ??= new WidgetSettings();
                Normalize(settings);
                return settings;
            }
            catch
            {
                var fallback = new WidgetSettings();
                Normalize(fallback);
                return fallback;
            }
        }

        private static WidgetSettings? TryReadSettingsFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<WidgetSettings>(json, JsonOptions);
            }
            catch
            {
                return null;
            }
        }

        public static void Normalize(WidgetSettings s)
        {
            s.ThemePreference = NormalizeThemePreference(s.ThemePreference);
            s.WidthDip = (double.IsNaN(s.WidthDip) || double.IsInfinity(s.WidthDip) || s.WidthDip <= 0)
                ? 380.0
                : Math.Clamp(s.WidthDip, 340.0, 760.0);

            if (s.CustomHeightDip.HasValue)
            {
                double h = s.CustomHeightDip.Value;
                s.CustomHeightDip = (double.IsNaN(h) || double.IsInfinity(h) || h < 230.0)
                    ? null
                    : Math.Clamp(h, 230.0, 900.0);
            }

            s.ClockLayout = string.Equals(s.ClockLayout, "Rows", StringComparison.OrdinalIgnoreCase)
                ? "Rows"
                : "Grid";

            s.TemperatureUnit = string.Equals(s.TemperatureUnit, "F", StringComparison.OrdinalIgnoreCase)
                ? "F"
                : "C";

            s.DefaultSound = NormalizeSoundMode(s.DefaultSound);

            s.MonitorScalePercent = s.MonitorScalePercent == null
                ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(s.MonitorScalePercent, StringComparer.OrdinalIgnoreCase);

            var cleanScales = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in s.MonitorScalePercent)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key))
                    cleanScales[kv.Key] = Math.Clamp(kv.Value, 85, 160);
            }
            s.MonitorScalePercent = cleanScales;

            s.TimeZones ??= new List<TimeZoneSlot>();
            if (s.TimeZones.Count == 0)
            {
                s.TimeZones = CreateDefaultTimeZones();
            }
            else
            {
                var defaults = CreateDefaultTimeZones();
                while (s.TimeZones.Count < 3)
                {
                    s.TimeZones.Add(defaults[s.TimeZones.Count % defaults.Count].Clone());
                }
                if (s.TimeZones.Count > 3)
                {
                    s.TimeZones = s.TimeZones.Take(3).ToList();
                }
            }

            for (int i = 0; i < s.TimeZones.Count; i++)
            {
                var z = s.TimeZones[i];
                if (string.IsNullOrWhiteSpace(z.Id)) z.Id = $"z{i + 1}";
                if (string.IsNullOrWhiteSpace(z.Alias)) z.Alias = $"Zone {i + 1}";
                if (z.Alias.Length > 12) z.Alias = z.Alias.Substring(0, 12);
                if (string.IsNullOrWhiteSpace(z.Code))
                    z.Code = z.Alias.Substring(0, Math.Min(3, z.Alias.Length)).ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(z.ColorHex))
                    z.ColorHex = ThemePalette.Swatches[i % ThemePalette.Swatches.Length].Hex;
            }

            if (!s.TimeZones.Any(z => z.IsHomeReference))
                s.TimeZones[0].IsHomeReference = true;
            else
            {
                bool seenHome = false;
                foreach (var z in s.TimeZones)
                {
                    if (z.IsHomeReference && !seenHome) seenHome = true;
                    else z.IsHomeReference = false;
                }
            }

            s.TimerPresets ??= new List<TimerPreset>();
            if (s.TimerPresets.Count == 0)
            {
                s.TimerPresets = CreateDefaultPresets();
            }

            for (int i = 0; i < s.TimerPresets.Count; i++)
            {
                var p = s.TimerPresets[i];
                if (string.IsNullOrWhiteSpace(p.Id)) p.Id = $"preset-{i + 1}";
                p.DurationSeconds = Math.Clamp(p.DurationSeconds, 10, 180 * 60);
                p.BreakSeconds = p.BreakSeconds <= 0 ? 0 : Math.Clamp(p.BreakSeconds, 60, 60 * 60);
                p.Cycles = p.BreakSeconds > 0 ? Math.Clamp(p.Cycles, 2, 8) : 1;
                p.Sound = NormalizeSoundMode(p.Sound);
                if (string.IsNullOrWhiteSpace(p.Name)) p.Name = $"{Math.Max(1, p.DurationSeconds / 60)}m Timer";
                if (p.Name.Length > 20) p.Name = p.Name.Substring(0, 20);
                if (string.IsNullOrWhiteSpace(p.ColorHex)) p.ColorHex = "#60CDFF";
            }

            if (string.IsNullOrWhiteSpace(s.ActivePresetId) ||
                !s.TimerPresets.Any(p => string.Equals(p.Id, s.ActivePresetId, StringComparison.OrdinalIgnoreCase)))
            {
                s.ActivePresetId = s.TimerPresets.FirstOrDefault(p => p.Id == "sprint15")?.Id ?? s.TimerPresets[0].Id;
            }
        }

        public static List<TimeZoneSlot> CreateDefaultTimeZones()
        {
            var localSlot = WorldClockService.CreateLocalDefaultSlot();
            var list = new List<TimeZoneSlot> { localSlot };

            void AddIfNotDuplicate(string id, string iana, string winId, string alias, string code, double lat, double lon, string color)
            {
                if (list.Count >= 3) return;
                if (list.Any(x => string.Equals(x.IanaId, iana, StringComparison.OrdinalIgnoreCase))) return;
                list.Add(new TimeZoneSlot
                {
                    Id = id,
                    IanaId = iana,
                    WindowsTimeZoneId = winId,
                    Alias = alias,
                    Code = code,
                    Latitude = lat,
                    Longitude = lon,
                    ColorHex = color,
                    IsHomeReference = false
                });
            }

            AddIfNotDuplicate("z2", "Asia/Bangkok", "SE Asia Standard Time", "Bangkok", "BKK", 13.756, 100.502, "#FBBF24");
            AddIfNotDuplicate("z3", "America/Los_Angeles", "Pacific Standard Time", "San Fran", "SFO", 37.775, -122.419, "#34D399");
            AddIfNotDuplicate("z3b", "Europe/Berlin", "W. Europe Standard Time", "Berlin", "BER", 52.52, 13.405, "#60CDFF");
            AddIfNotDuplicate("z3c", "America/New_York", "Eastern Standard Time", "New York", "NYC", 40.713, -74.006, "#A78BFA");

            for (int i = 0; i < list.Count; i++) list[i].Id = $"z{i + 1}";
            return list;
        }

        public static List<TimerPreset> CreateDefaultPresets() => new List<TimerPreset>
        {
            new TimerPreset { Id = "break5", Name = "5m Break", DurationSeconds = 5 * 60, BreakSeconds = 0, Cycles = 1, Sound = "Chime", ColorHex = "#34D399" },
            new TimerPreset { Id = "sprint15", Name = "15m Sprint", DurationSeconds = 15 * 60, BreakSeconds = 0, Cycles = 1, Sound = "Chime", ColorHex = "#60CDFF" },
            new TimerPreset { Id = "focus25", Name = "25m Focus", DurationSeconds = 25 * 60, BreakSeconds = 5 * 60, Cycles = 4, Sound = "Bell", ColorHex = "#A78BFA" },
            new TimerPreset { Id = "deep45", Name = "45m Deep", DurationSeconds = 45 * 60, BreakSeconds = 10 * 60, Cycles = 2, Sound = "Pulse", ColorHex = "#FBBF24" }
        };

        public static string NormalizeThemePreference(string? preference)
        {
            if (string.Equals(preference, "Dark", StringComparison.OrdinalIgnoreCase)) return "Dark";
            if (string.Equals(preference, "Light", StringComparison.OrdinalIgnoreCase)) return "Light";
            return "Auto";
        }

        public static string NormalizeSoundMode(string? sound)
        {
            if (string.Equals(sound, "Bell", StringComparison.OrdinalIgnoreCase)) return "Bell";
            if (string.Equals(sound, "Pulse", StringComparison.OrdinalIgnoreCase)) return "Pulse";
            if (string.Equals(sound, "Off", StringComparison.OrdinalIgnoreCase)) return "Off";
            return "Chime";
        }

        private static readonly object SaveLock = new object();

        public static void WriteAtomicText(string path, string content)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            string tmpPath = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
            try
            {
                File.WriteAllText(tmpPath, content);
                File.Move(tmpPath, path, overwrite: true);
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }

        public static void Save(WidgetSettings settings)
        {
            try
            {
                lock (SaveLock)
                {
                    string json = JsonSerializer.Serialize(settings, JsonOptions);
                    WriteAtomicText(ActiveSettingsPath, json);
                    if (!string.Equals(ActiveSettingsPath, FallbackSettingsPath, StringComparison.OrdinalIgnoreCase))
                    {
                        try { WriteAtomicText(FallbackSettingsPath, json); } catch { }
                    }
                }
            }
            catch { }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                object? val = key?.GetValue(AppRunName);
                return val != null && !string.IsNullOrWhiteSpace(val.ToString());
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartWithWindows(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                if (key == null) return false;
                if (enable)
                {
                    string? exePath = Environment.ProcessPath;
                    if (string.IsNullOrWhiteSpace(exePath)) return false;
                    key.SetValue(AppRunName, $"\"{exePath}\"");
                }
                else
                {
                    key.DeleteValue(AppRunName, false);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
