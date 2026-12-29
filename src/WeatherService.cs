using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TimePulse
{
    /// <summary>
    /// Zero-API-key live weather &amp; optional city geocoding powered by Open-Meteo,
    /// with offline weather-cache.json hydration and 6-hour stale retention.
    /// </summary>
    public sealed class WeatherService : IDisposable
    {
        private static readonly TimeSpan StaleTtl = TimeSpan.FromHours(6);
        private readonly HttpClient _http;
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, ZoneWeatherSnapshot> _cache =
            new Dictionary<string, ZoneWeatherSnapshot>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();
        private bool _disposed;

        public WeatherService()
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("TimePulse/1.0 (Windows 11 Desktop Widget)");
            LoadCache();
        }

        public static string MakeSlotKey(double lat, double lon) =>
            string.Create(CultureInfo.InvariantCulture, $"{lat:F2},{lon:F2}");

        public ZoneWeatherSnapshot? GetCached(TimeZoneSlot slot)
        {
            if (!slot.Latitude.HasValue || !slot.Longitude.HasValue) return null;
            string key = MakeSlotKey(slot.Latitude.Value, slot.Longitude.Value);
            lock (_lock)
            {
                if (_cache.TryGetValue(key, out var snap))
                {
                    if (DateTimeOffset.UtcNow - snap.FetchedUtc <= StaleTtl)
                        return snap;
                }
            }
            return null;
        }

        public async Task<bool> RefreshZonesAsync(IReadOnlyList<TimeZoneSlot> slots, CancellationToken ct)
        {
            if (_disposed) return false;
            var targets = slots
                .Where(s => s.Latitude.HasValue && s.Longitude.HasValue)
                .Select(s => (Slot: s, Key: MakeSlotKey(s.Latitude!.Value, s.Longitude!.Value)))
                .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            if (targets.Count == 0) return false;

            bool entered = false;
            try
            {
                await _refreshLock.WaitAsync(ct).ConfigureAwait(false);
                entered = true;
                if (_disposed) return false;

                string lats = string.Join(",", targets.Select(t => t.Slot.Latitude!.Value.ToString("F4", CultureInfo.InvariantCulture)));
                string lons = string.Join(",", targets.Select(t => t.Slot.Longitude!.Value.ToString("F4", CultureInfo.InvariantCulture)));
                string url =
                    $"https://api.open-meteo.com/v1/forecast?latitude={lats}&longitude={lons}" +
                    "&current=temperature_2m,apparent_temperature,weather_code,is_day" +
                    "&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1";

                using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) return false;
                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var parsed = ParseForecastJson(json, targets.Select(t => t.Key).ToList(), DateTimeOffset.UtcNow);
                if (parsed.Count == 0) return false;

                lock (_lock)
                {
                    foreach (var snap in parsed)
                        _cache[snap.SlotKey] = snap;
                }
                SaveCache();
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (entered && !_disposed)
                {
                    try { _refreshLock.Release(); } catch { }
                }
            }
        }

        public static List<ZoneWeatherSnapshot> ParseForecastJson(
            string json,
            IReadOnlyList<string> expectedKeys,
            DateTimeOffset fetchedUtc)
        {
            var result = new List<ZoneWeatherSnapshot>();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                string key = expectedKeys.Count > 0 ? expectedKeys[0] : "0.00,0.00";
                var snap = ParseSingleForecastElement(root, key, fetchedUtc);
                if (snap != null) result.Add(snap);
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                int idx = 0;
                foreach (var elem in root.EnumerateArray())
                {
                    string key = idx < expectedKeys.Count ? expectedKeys[idx] : $"slot-{idx}";
                    var snap = ParseSingleForecastElement(elem, key, fetchedUtc);
                    if (snap != null) result.Add(snap);
                    idx++;
                }
            }
            return result;
        }

        private static ZoneWeatherSnapshot? ParseSingleForecastElement(
            JsonElement elem,
            string key,
            DateTimeOffset fetchedUtc)
        {
            if (!elem.TryGetProperty("current", out var cur) || cur.ValueKind != JsonValueKind.Object)
                return null;

            double temp = TryGetDouble(cur, "temperature_2m", 0);
            double feels = TryGetDouble(cur, "apparent_temperature", temp);
            int wmo = TryGetInt(cur, "weather_code", 0);
            bool isDay = TryGetInt(cur, "is_day", 1) == 1;

            double hi = temp;
            double lo = temp;
            if (elem.TryGetProperty("daily", out var daily) && daily.ValueKind == JsonValueKind.Object)
            {
                hi = TryGetFirstArrayDouble(daily, "temperature_2m_max", temp);
                lo = TryGetFirstArrayDouble(daily, "temperature_2m_min", temp);
            }

            return new ZoneWeatherSnapshot
            {
                SlotKey = key,
                TemperatureC = temp,
                FeelsLikeC = feels,
                HighC = hi,
                LowC = lo,
                WmoCode = wmo,
                IsDay = isDay,
                FetchedUtc = fetchedUtc
            };
        }

        public async Task<List<CityCatalogEntry>> SearchCitiesOnlineAsync(string query, CancellationToken ct)
        {
            var results = new List<CityCatalogEntry>();
            string trimmed = (query ?? string.Empty).Trim();
            if (trimmed.Length < 2) return results;

            string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(trimmed)}&count=6&language=en&format=json";
            try
            {
                using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) return results;
                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array)
                    return results;

                foreach (var item in arr.EnumerateArray())
                {
                    string name = item.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                    string country = item.TryGetProperty("country", out var cEl) ? (cEl.GetString() ?? string.Empty) : string.Empty;
                    string admin1 = item.TryGetProperty("admin1", out var aEl) ? (aEl.GetString() ?? string.Empty) : string.Empty;
                    string iana = item.TryGetProperty("timezone", out var tzEl) ? (tzEl.GetString() ?? "UTC") : "UTC";
                    double lat = TryGetDouble(item, "latitude", 0);
                    double lon = TryGetDouble(item, "longitude", 0);
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    string alias = name.Length <= 12 ? name : name.Substring(0, 12);
                    string code = alias.Replace(" ", "").Substring(0, Math.Min(3, alias.Replace(" ", "").Length)).ToUpperInvariant();
                    string region = string.IsNullOrWhiteSpace(admin1) ? country : $"{admin1}, {country}";

                    results.Add(new CityCatalogEntry
                    {
                        City = alias,
                        Code = code,
                        Region = string.IsNullOrWhiteSpace(region) ? iana : region,
                        IanaId = iana,
                        WindowsTimeZoneId = WorldClockService.ConvertIanaToWindowsOrFallback(iana),
                        Latitude = lat,
                        Longitude = lon,
                        IsOnlineResult = true
                    });
                }
            }
            catch { }

            return results;
        }

        public static (WeatherConditionKind Kind, string Label) MapWmoCode(int wmo) => wmo switch
        {
            0 => (WeatherConditionKind.Clear, "Clear"),
            1 or 2 => (WeatherConditionKind.PartlyCloudy, "Partly Cloudy"),
            3 => (WeatherConditionKind.Cloudy, "Overcast"),
            45 or 48 => (WeatherConditionKind.Fog, "Fog"),
            51 or 53 or 55 or 56 or 57 => (WeatherConditionKind.Rain, "Drizzle"),
            61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => (WeatherConditionKind.Rain, "Rain"),
            71 or 73 or 75 or 77 or 85 or 86 => (WeatherConditionKind.Snow, "Snow"),
            95 or 96 or 99 => (WeatherConditionKind.Storm, "Thunderstorm"),
            _ => (WeatherConditionKind.Cloudy, "Cloudy")
        };

        public static int ConvertTemp(double tempC, string unit)
        {
            if (string.Equals(unit, "F", StringComparison.OrdinalIgnoreCase))
                return (int)Math.Round(tempC * 9.0 / 5.0 + 32.0, MidpointRounding.AwayFromZero);
            return (int)Math.Round(tempC, MidpointRounding.AwayFromZero);
        }

        public static string FormatTemp(double tempC, string unit, bool includeUnitLetter)
        {
            int val = ConvertTemp(tempC, unit);
            string u = string.Equals(unit, "F", StringComparison.OrdinalIgnoreCase) ? "F" : "C";
            return includeUnitLetter ? $"{val}°{u}" : $"{val}°";
        }

        private void LoadCache()
        {
            try
            {
                string path = SettingsManager.ActiveWeatherCachePath;
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path);
                var list = JsonSerializer.Deserialize<List<ZoneWeatherSnapshot>>(json, SettingsManager.JsonOptions);
                if (list == null) return;
                lock (_lock)
                {
                    foreach (var s in list)
                    {
                        if (!string.IsNullOrWhiteSpace(s.SlotKey))
                            _cache[s.SlotKey] = s;
                    }
                }
            }
            catch { }
        }

        private void SaveCache()
        {
            try
            {
                List<ZoneWeatherSnapshot> list;
                lock (_lock) list = _cache.Values.ToList();
                string json = JsonSerializer.Serialize(list, SettingsManager.JsonOptions);
                SettingsManager.WriteAtomicText(SettingsManager.ActiveWeatherCachePath, json);
            }
            catch { }
        }

        private static double TryGetDouble(JsonElement el, string prop, double fallback)
        {
            if (el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out double v))
                return v;
            return fallback;
        }

        private static int TryGetInt(JsonElement el, string prop, int fallback)
        {
            if (el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int v))
                return v;
            return fallback;
        }

        private static double TryGetFirstArrayDouble(JsonElement el, string prop, double fallback)
        {
            if (el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out double v))
                        return v;
                    break;
                }
            }
            return fallback;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _http.Dispose();
            _refreshLock.Dispose();
        }
    }
}
