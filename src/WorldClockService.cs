using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TimePulse
{
    public static class WorldClockService
    {
        public static readonly IReadOnlyList<CityCatalogEntry> BuiltInCities = new[]
        {
            new CityCatalogEntry { City = "Berlin", Code = "BER", Region = "Germany (CET/CEST)", IanaId = "Europe/Berlin", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 52.52, Longitude = 13.405 },
            new CityCatalogEntry { City = "Bangkok", Code = "BKK", Region = "Thailand (ICT)", IanaId = "Asia/Bangkok", WindowsTimeZoneId = "SE Asia Standard Time", Latitude = 13.756, Longitude = 100.502 },
            new CityCatalogEntry { City = "San Fran", Code = "SFO", Region = "US Pacific (PST/PDT)", IanaId = "America/Los_Angeles", WindowsTimeZoneId = "Pacific Standard Time", Latitude = 37.775, Longitude = -122.419 },
            new CityCatalogEntry { City = "New York", Code = "NYC", Region = "US Eastern (EST/EDT)", IanaId = "America/New_York", WindowsTimeZoneId = "Eastern Standard Time", Latitude = 40.713, Longitude = -74.006 },
            new CityCatalogEntry { City = "London", Code = "LON", Region = "United Kingdom (GMT/BST)", IanaId = "Europe/London", WindowsTimeZoneId = "GMT Standard Time", Latitude = 51.507, Longitude = -0.128 },
            new CityCatalogEntry { City = "Tokyo", Code = "TYO", Region = "Japan (JST)", IanaId = "Asia/Tokyo", WindowsTimeZoneId = "Tokyo Standard Time", Latitude = 35.676, Longitude = 139.650 },
            new CityCatalogEntry { City = "Singapore", Code = "SGP", Region = "Singapore (SGT)", IanaId = "Asia/Singapore", WindowsTimeZoneId = "Singapore Standard Time", Latitude = 1.352, Longitude = 103.820 },
            new CityCatalogEntry { City = "Sydney", Code = "SYD", Region = "Australia (AEDT/AEST)", IanaId = "Australia/Sydney", WindowsTimeZoneId = "AUS Eastern Standard Time", Latitude = -33.869, Longitude = 151.209 },
            new CityCatalogEntry { City = "Dubai", Code = "DXB", Region = "UAE (GST)", IanaId = "Asia/Dubai", WindowsTimeZoneId = "Arabian Standard Time", Latitude = 25.205, Longitude = 55.271 },
            new CityCatalogEntry { City = "Bengaluru", Code = "BLR", Region = "India (IST)", IanaId = "Asia/Kolkata", WindowsTimeZoneId = "India Standard Time", Latitude = 12.972, Longitude = 77.595 },
            new CityCatalogEntry { City = "Seoul", Code = "SEL", Region = "South Korea (KST)", IanaId = "Asia/Seoul", WindowsTimeZoneId = "Korea Standard Time", Latitude = 37.567, Longitude = 126.978 },
            new CityCatalogEntry { City = "Shanghai", Code = "SHA", Region = "China (CST)", IanaId = "Asia/Shanghai", WindowsTimeZoneId = "China Standard Time", Latitude = 31.230, Longitude = 121.474 },
            new CityCatalogEntry { City = "Hong Kong", Code = "HKG", Region = "Hong Kong (HKT)", IanaId = "Asia/Hong_Kong", WindowsTimeZoneId = "China Standard Time", Latitude = 22.319, Longitude = 114.169 },
            new CityCatalogEntry { City = "Taipei", Code = "TPE", Region = "Taiwan (CST)", IanaId = "Asia/Taipei", WindowsTimeZoneId = "Taipei Standard Time", Latitude = 25.033, Longitude = 121.565 },
            new CityCatalogEntry { City = "Zurich", Code = "ZRH", Region = "Switzerland (CET/CEST)", IanaId = "Europe/Zurich", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 47.377, Longitude = 8.542 },
            new CityCatalogEntry { City = "Munich", Code = "MUC", Region = "Germany (CET/CEST)", IanaId = "Europe/Berlin", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 48.135, Longitude = 11.582 },
            new CityCatalogEntry { City = "Frankfurt", Code = "FRA", Region = "Germany (CET/CEST)", IanaId = "Europe/Berlin", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 50.111, Longitude = 8.682 },
            new CityCatalogEntry { City = "Paris", Code = "PAR", Region = "France (CET/CEST)", IanaId = "Europe/Paris", WindowsTimeZoneId = "Romance Standard Time", Latitude = 48.857, Longitude = 2.352 },
            new CityCatalogEntry { City = "Amsterdam", Code = "AMS", Region = "Netherlands (CET/CEST)", IanaId = "Europe/Amsterdam", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 52.368, Longitude = 4.904 },
            new CityCatalogEntry { City = "Stockholm", Code = "STO", Region = "Sweden (CET/CEST)", IanaId = "Europe/Stockholm", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 59.329, Longitude = 18.069 },
            new CityCatalogEntry { City = "Madrid", Code = "MAD", Region = "Spain (CET/CEST)", IanaId = "Europe/Madrid", WindowsTimeZoneId = "Romance Standard Time", Latitude = 40.417, Longitude = -3.704 },
            new CityCatalogEntry { City = "Rome", Code = "ROM", Region = "Italy (CET/CEST)", IanaId = "Europe/Rome", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 41.903, Longitude = 12.496 },
            new CityCatalogEntry { City = "Vienna", Code = "VIE", Region = "Austria (CET/CEST)", IanaId = "Europe/Vienna", WindowsTimeZoneId = "W. Europe Standard Time", Latitude = 48.208, Longitude = 16.374 },
            new CityCatalogEntry { City = "Warsaw", Code = "WAW", Region = "Poland (CET/CEST)", IanaId = "Europe/Warsaw", WindowsTimeZoneId = "Central European Standard Time", Latitude = 52.230, Longitude = 21.012 },
            new CityCatalogEntry { City = "Istanbul", Code = "IST", Region = "Turkey (TRT)", IanaId = "Europe/Istanbul", WindowsTimeZoneId = "Turkey Standard Time", Latitude = 41.008, Longitude = 28.978 },
            new CityCatalogEntry { City = "Dublin", Code = "DUB", Region = "Ireland (GMT/IST)", IanaId = "Europe/Dublin", WindowsTimeZoneId = "GMT Standard Time", Latitude = 53.350, Longitude = -6.260 },
            new CityCatalogEntry { City = "Lisbon", Code = "LIS", Region = "Portugal (WET/WEST)", IanaId = "Europe/Lisbon", WindowsTimeZoneId = "GMT Standard Time", Latitude = 38.722, Longitude = -9.139 },
            new CityCatalogEntry { City = "Helsinki", Code = "HEL", Region = "Finland (EET/EEST)", IanaId = "Europe/Helsinki", WindowsTimeZoneId = "FLE Standard Time", Latitude = 60.170, Longitude = 24.938 },
            new CityCatalogEntry { City = "Athens", Code = "ATH", Region = "Greece (EET/EEST)", IanaId = "Europe/Athens", WindowsTimeZoneId = "GTB Standard Time", Latitude = 37.984, Longitude = 23.728 },
            new CityCatalogEntry { City = "Seattle", Code = "SEA", Region = "US Pacific (PST/PDT)", IanaId = "America/Los_Angeles", WindowsTimeZoneId = "Pacific Standard Time", Latitude = 47.606, Longitude = -122.332 },
            new CityCatalogEntry { City = "Los Angeles", Code = "LAX", Region = "US Pacific (PST/PDT)", IanaId = "America/Los_Angeles", WindowsTimeZoneId = "Pacific Standard Time", Latitude = 34.052, Longitude = -118.244 },
            new CityCatalogEntry { City = "Denver", Code = "DEN", Region = "US Mountain (MST/MDT)", IanaId = "America/Denver", WindowsTimeZoneId = "Mountain Standard Time", Latitude = 39.739, Longitude = -104.990 },
            new CityCatalogEntry { City = "Austin", Code = "AUS", Region = "US Central (CST/CDT)", IanaId = "America/Chicago", WindowsTimeZoneId = "Central Standard Time", Latitude = 30.267, Longitude = -97.743 },
            new CityCatalogEntry { City = "Chicago", Code = "CHI", Region = "US Central (CST/CDT)", IanaId = "America/Chicago", WindowsTimeZoneId = "Central Standard Time", Latitude = 41.878, Longitude = -87.630 },
            new CityCatalogEntry { City = "Boston", Code = "BOS", Region = "US Eastern (EST/EDT)", IanaId = "America/New_York", WindowsTimeZoneId = "Eastern Standard Time", Latitude = 42.360, Longitude = -71.059 },
            new CityCatalogEntry { City = "Miami", Code = "MIA", Region = "US Eastern (EST/EDT)", IanaId = "America/New_York", WindowsTimeZoneId = "Eastern Standard Time", Latitude = 25.762, Longitude = -80.192 },
            new CityCatalogEntry { City = "Toronto", Code = "YYZ", Region = "Canada (EST/EDT)", IanaId = "America/Toronto", WindowsTimeZoneId = "Eastern Standard Time", Latitude = 43.653, Longitude = -79.383 },
            new CityCatalogEntry { City = "Vancouver", Code = "YVR", Region = "Canada (PST/PDT)", IanaId = "America/Vancouver", WindowsTimeZoneId = "Pacific Standard Time", Latitude = 49.283, Longitude = -123.121 },
            new CityCatalogEntry { City = "Mexico City", Code = "MEX", Region = "Mexico (CST)", IanaId = "America/Mexico_City", WindowsTimeZoneId = "Central Standard Time (Mexico)", Latitude = 19.433, Longitude = -99.133 },
            new CityCatalogEntry { City = "São Paulo", Code = "GRU", Region = "Brazil (BRT)", IanaId = "America/Sao_Paulo", WindowsTimeZoneId = "E. South America Standard Time", Latitude = -23.551, Longitude = -46.633 },
            new CityCatalogEntry { City = "Buenos Aires", Code = "EZE", Region = "Argentina (ART)", IanaId = "America/Argentina/Buenos_Aires", WindowsTimeZoneId = "Argentina Standard Time", Latitude = -34.604, Longitude = -58.382 },
            new CityCatalogEntry { City = "Santiago", Code = "SCL", Region = "Chile (CLT/CLST)", IanaId = "America/Santiago", WindowsTimeZoneId = "Pacific SA Standard Time", Latitude = -33.449, Longitude = -70.669 },
            new CityCatalogEntry { City = "Bogotá", Code = "BOG", Region = "Colombia (COT)", IanaId = "America/Bogota", WindowsTimeZoneId = "SA Pacific Standard Time", Latitude = 4.711, Longitude = -74.072 },
            new CityCatalogEntry { City = "Honolulu", Code = "HNL", Region = "US Hawaii (HST)", IanaId = "Pacific/Honolulu", WindowsTimeZoneId = "Hawaiian Standard Time", Latitude = 21.307, Longitude = -157.858 },
            new CityCatalogEntry { City = "Auckland", Code = "AKL", Region = "New Zealand (NZDT/NZST)", IanaId = "Pacific/Auckland", WindowsTimeZoneId = "New Zealand Standard Time", Latitude = -36.849, Longitude = 174.763 },
            new CityCatalogEntry { City = "Melbourne", Code = "MEL", Region = "Australia (AEDT/AEST)", IanaId = "Australia/Melbourne", WindowsTimeZoneId = "AUS Eastern Standard Time", Latitude = -37.814, Longitude = 144.963 },
            new CityCatalogEntry { City = "Brisbane", Code = "BNE", Region = "Australia (AEST)", IanaId = "Australia/Brisbane", WindowsTimeZoneId = "E. Australia Standard Time", Latitude = -27.470, Longitude = 153.025 },
            new CityCatalogEntry { City = "Perth", Code = "PER", Region = "Australia (AWST)", IanaId = "Australia/Perth", WindowsTimeZoneId = "W. Australia Standard Time", Latitude = -31.951, Longitude = 115.861 },
            new CityCatalogEntry { City = "Jakarta", Code = "JKT", Region = "Indonesia (WIB)", IanaId = "Asia/Jakarta", WindowsTimeZoneId = "SE Asia Standard Time", Latitude = -6.209, Longitude = 106.846 },
            new CityCatalogEntry { City = "Kuala Lumpur", Code = "KUL", Region = "Malaysia (MYT)", IanaId = "Asia/Kuala_Lumpur", WindowsTimeZoneId = "Singapore Standard Time", Latitude = 3.139, Longitude = 101.687 },
            new CityCatalogEntry { City = "Ho Chi Minh", Code = "SGN", Region = "Vietnam (ICT)", IanaId = "Asia/Ho_Chi_Minh", WindowsTimeZoneId = "SE Asia Standard Time", Latitude = 10.823, Longitude = 106.630 },
            new CityCatalogEntry { City = "Manila", Code = "MNL", Region = "Philippines (PHT)", IanaId = "Asia/Manila", WindowsTimeZoneId = "Singapore Standard Time", Latitude = 14.599, Longitude = 120.984 },
            new CityCatalogEntry { City = "Mumbai", Code = "BOM", Region = "India (IST)", IanaId = "Asia/Kolkata", WindowsTimeZoneId = "India Standard Time", Latitude = 19.076, Longitude = 72.878 },
            new CityCatalogEntry { City = "New Delhi", Code = "DEL", Region = "India (IST)", IanaId = "Asia/Kolkata", WindowsTimeZoneId = "India Standard Time", Latitude = 28.614, Longitude = 77.209 },
            new CityCatalogEntry { City = "Riyadh", Code = "RUH", Region = "Saudi Arabia (AST)", IanaId = "Asia/Riyadh", WindowsTimeZoneId = "Arab Standard Time", Latitude = 24.714, Longitude = 46.675 },
            new CityCatalogEntry { City = "Tel Aviv", Code = "TLV", Region = "Israel (IST/IDT)", IanaId = "Asia/Jerusalem", WindowsTimeZoneId = "Israel Standard Time", Latitude = 32.085, Longitude = 34.782 },
            new CityCatalogEntry { City = "Cairo", Code = "CAI", Region = "Egypt (EET)", IanaId = "Africa/Cairo", WindowsTimeZoneId = "Egypt Standard Time", Latitude = 30.044, Longitude = 31.236 },
            new CityCatalogEntry { City = "Johannesburg", Code = "JNB", Region = "South Africa (SAST)", IanaId = "Africa/Johannesburg", WindowsTimeZoneId = "South Africa Standard Time", Latitude = -26.204, Longitude = 28.047 },
            new CityCatalogEntry { City = "Lagos", Code = "LOS", Region = "Nigeria (WAT)", IanaId = "Africa/Lagos", WindowsTimeZoneId = "W. Central Africa Standard Time", Latitude = 6.524, Longitude = 3.379 },
            new CityCatalogEntry { City = "Nairobi", Code = "NBO", Region = "Kenya (EAT)", IanaId = "Africa/Nairobi", WindowsTimeZoneId = "E. Africa Standard Time", Latitude = -1.292, Longitude = 36.822 },
            new CityCatalogEntry { City = "UTC", Code = "UTC", Region = "Coordinated Universal Time", IanaId = "UTC", WindowsTimeZoneId = "UTC", Latitude = null, Longitude = null }
        };

        public static TimeZoneSlot CreateLocalDefaultSlot()
        {
            var local = TimeZoneInfo.Local;
            string iana = "Europe/Berlin";
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(local.Id, out string? converted) && !string.IsNullOrWhiteSpace(converted))
                iana = converted;
            else if (local.Id.Contains('/'))
                iana = local.Id;

            var match = BuiltInCities.FirstOrDefault(c =>
                string.Equals(c.IanaId, iana, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.WindowsTimeZoneId, local.Id, StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                return new TimeZoneSlot
                {
                    Id = "z1",
                    IanaId = match.IanaId,
                    WindowsTimeZoneId = match.WindowsTimeZoneId,
                    Alias = match.City,
                    Code = match.Code,
                    Latitude = match.Latitude,
                    Longitude = match.Longitude,
                    ColorHex = "#60CDFF",
                    IsHomeReference = true
                };
            }

            string cityGuess = iana.Contains('/') ? iana.Split('/').Last().Replace('_', ' ') : "Local";
            if (cityGuess.Length > 12) cityGuess = cityGuess.Substring(0, 12);
            return new TimeZoneSlot
            {
                Id = "z1",
                IanaId = iana,
                WindowsTimeZoneId = local.Id,
                Alias = cityGuess,
                Code = cityGuess.Substring(0, Math.Min(3, cityGuess.Length)).ToUpperInvariant(),
                Latitude = null,
                Longitude = null,
                ColorHex = "#60CDFF",
                IsHomeReference = true
            };
        }

        public static TimeZoneInfo ResolveTimeZone(TimeZoneSlot slot)
        {
            return ResolveTimeZone(slot.IanaId, slot.WindowsTimeZoneId);
        }

        public static TimeZoneInfo ResolveTimeZone(string? ianaId, string? windowsId)
        {
            if (!string.IsNullOrWhiteSpace(windowsId))
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(windowsId); } catch { }
            }
            if (!string.IsNullOrWhiteSpace(ianaId))
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(ianaId); } catch { }
                if (TimeZoneInfo.TryConvertIanaIdToWindowsId(ianaId, out string? win) && !string.IsNullOrWhiteSpace(win))
                {
                    try { return TimeZoneInfo.FindSystemTimeZoneById(win); } catch { }
                }
            }
            return TimeZoneInfo.Utc;
        }

        public static string ConvertIanaToWindowsOrFallback(string ianaId)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(ianaId, out string? win) && !string.IsNullOrWhiteSpace(win))
                return win;
            return ianaId;
        }

        public static DateTimeOffset GetTimeInZone(DateTimeOffset utcNow, TimeZoneSlot slot)
        {
            var tz = ResolveTimeZone(slot);
            return TimeZoneInfo.ConvertTime(utcNow, tz);
        }

        public static string FormatClock(DateTimeOffset localInZone, bool use24Hour, bool showSeconds)
        {
            if (use24Hour)
                return showSeconds
                    ? localInZone.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                    : localInZone.ToString("HH:mm", CultureInfo.InvariantCulture);

            return showSeconds
                ? localInZone.ToString("h:mm:ss tt", CultureInfo.InvariantCulture)
                : localInZone.ToString("h:mm tt", CultureInfo.InvariantCulture);
        }

        public static (string OffsetLabel, string DayDeltaBadge) ComputeRelativeOffset(
            DateTimeOffset utcNow,
            TimeZoneSlot target,
            TimeZoneSlot home)
        {
            var targetTz = ResolveTimeZone(target);
            var homeTz = ResolveTimeZone(home);

            var targetTime = TimeZoneInfo.ConvertTime(utcNow, targetTz);
            var homeTime = TimeZoneInfo.ConvertTime(utcNow, homeTz);

            int diffMinutes = (int)Math.Round((targetTime.Offset - homeTime.Offset).TotalMinutes);

            string label;
            if (target.IsHomeReference || (string.Equals(target.Id, home.Id, StringComparison.OrdinalIgnoreCase) && diffMinutes == 0))
            {
                label = "Local";
            }
            else if (diffMinutes == 0)
            {
                label = "Same";
            }
            else
            {
                string sign = diffMinutes > 0 ? "+" : "\u2212";
                int abs = Math.Abs(diffMinutes);
                int hrs = abs / 60;
                int rem = abs % 60;
                label = rem == 0 ? $"{sign}{hrs}h" : $"{sign}{hrs}h{rem}m";
            }

            string dayBadge = string.Empty;
            int dayDiff = (targetTime.Date - homeTime.Date).Days;
            if (dayDiff > 0) dayBadge = $"+{dayDiff}d";
            else if (dayDiff < 0) dayBadge = $"\u2212{Math.Abs(dayDiff)}d";

            return (label, dayBadge);
        }

        public static List<CityCatalogEntry> SearchOffline(string? query, int maxResults = 32)
        {
            string q = (query ?? string.Empty).Trim();
            var results = new List<CityCatalogEntry>();

            foreach (var c in BuiltInCities)
            {
                if (q.Length == 0 ||
                    c.City.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    c.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    c.Region.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    c.IanaId.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(c);
                    if (results.Count >= maxResults) return results;
                }
            }

            if (q.Length >= 2 && results.Count < maxResults)
            {
                foreach (var sysTz in TimeZoneInfo.GetSystemTimeZones())
                {
                    if (sysTz.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        sysTz.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
                    {
                        string iana = TimeZoneInfo.TryConvertWindowsIdToIanaId(sysTz.Id, out string? conv) && !string.IsNullOrWhiteSpace(conv)
                            ? conv
                            : sysTz.Id;
                        if (results.Any(r => string.Equals(r.WindowsTimeZoneId, sysTz.Id, StringComparison.OrdinalIgnoreCase) && r.Latitude == null))
                            continue;

                        string shortName = iana.Contains('/') ? iana.Split('/').Last().Replace('_', ' ') : sysTz.Id;
                        if (shortName.Length > 12) shortName = shortName.Substring(0, 12);
                        results.Add(new CityCatalogEntry
                        {
                            City = shortName,
                            Code = shortName.Substring(0, Math.Min(3, shortName.Length)).ToUpperInvariant(),
                            Region = sysTz.DisplayName,
                            IanaId = iana,
                            WindowsTimeZoneId = sysTz.Id,
                            Latitude = null,
                            Longitude = null
                        });
                        if (results.Count >= maxResults) break;
                    }
                }
            }

            return results;
        }
    }
}
