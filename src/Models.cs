using System;
using System.Collections.Generic;

namespace TimePulse
{
    public enum TimerStatus
    {
        Idle,
        Running,
        Paused,
        Done
    }

    public enum TimerPhase
    {
        Focus,
        Break
    }

    public enum WeatherConditionKind
    {
        Clear,
        PartlyCloudy,
        Cloudy,
        Fog,
        Rain,
        Snow,
        Storm
    }

    public sealed class TimeZoneSlot
    {
        public string Id { get; set; } = string.Empty;
        public string WindowsTimeZoneId { get; set; } = "UTC";
        public string IanaId { get; set; } = "UTC";
        public string Alias { get; set; } = "UTC";
        public string Code { get; set; } = "UTC";
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string ColorHex { get; set; } = "#60CDFF";
        public bool IsHomeReference { get; set; }

        public TimeZoneSlot Clone() => new TimeZoneSlot
        {
            Id = Id,
            WindowsTimeZoneId = WindowsTimeZoneId,
            IanaId = IanaId,
            Alias = Alias,
            Code = Code,
            Latitude = Latitude,
            Longitude = Longitude,
            ColorHex = ColorHex,
            IsHomeReference = IsHomeReference
        };
    }

    public sealed class CityCatalogEntry
    {
        public string City { get; init; } = string.Empty;
        public string Code { get; init; } = string.Empty;
        public string Region { get; init; } = string.Empty;
        public string IanaId { get; init; } = "UTC";
        public string WindowsTimeZoneId { get; init; } = "UTC";
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public bool IsOnlineResult { get; init; }
    }

    public sealed class ZoneWeatherSnapshot
    {
        public string SlotKey { get; set; } = string.Empty;
        public double TemperatureC { get; set; }
        public double FeelsLikeC { get; set; }
        public double HighC { get; set; }
        public double LowC { get; set; }
        public int WmoCode { get; set; }
        public bool IsDay { get; set; } = true;
        public DateTimeOffset FetchedUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed class TimerPreset
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = "15m Sprint";
        public int DurationSeconds { get; set; } = 900;
        public int BreakSeconds { get; set; }
        public int Cycles { get; set; } = 1;
        public string Sound { get; set; } = "Chime";
        public string ColorHex { get; set; } = "#60CDFF";

        public TimerPreset Clone() => new TimerPreset
        {
            Id = Id,
            Name = Name,
            DurationSeconds = DurationSeconds,
            BreakSeconds = BreakSeconds,
            Cycles = Cycles,
            Sound = Sound,
            ColorHex = ColorHex
        };
    }

    public sealed class TimerVisualColor
    {
        public byte R { get; init; }
        public byte G { get; init; }
        public byte B { get; init; }
        public byte FillAlpha { get; init; }
        public bool Pulse { get; init; }
        public string TierLabel { get; init; } = "Ready";
    }

    public sealed class TimerStateSnapshot
    {
        public string PresetId { get; init; } = string.Empty;
        public string PresetName { get; init; } = string.Empty;
        public TimerStatus Status { get; init; }
        public TimerPhase Phase { get; init; }
        public int CurrentCycle { get; init; } = 1;
        public int TotalCycles { get; init; } = 1;
        public int TotalSeconds { get; init; }
        public int RemainingSeconds { get; init; }
        public double RemainingRatio { get; init; }
        public int OvertimeSeconds { get; init; }
    }

    public sealed class WidgetSettings
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public int LeftPx { get; set; }
        public int TopPx { get; set; }
        public bool HasPixelPosition { get; set; }
        public bool HasPosition { get; set; }

        public double WidthDip { get; set; } = 380.0;
        public double? CustomHeightDip { get; set; }

        public bool AlwaysOnTop { get; set; } = true;
        public bool StartMinimized { get; set; }
        public bool LastWindowVisible { get; set; } = true;
        public bool Use24HourClock { get; set; } = true;
        public bool ShowSeconds { get; set; }
        public string ClockLayout { get; set; } = "Grid"; // "Grid" | "Rows"
        public bool ShowWeather { get; set; } = true;
        public string TemperatureUnit { get; set; } = "C"; // "C" | "F"

        public bool AutoStartOnPresetClick { get; set; } = true;
        public bool CountOvertime { get; set; } = true;
        public string DefaultSound { get; set; } = "Chime"; // "Chime" | "Bell" | "Pulse" | "Off"
        public bool HotkeysEnabled { get; set; } = true;
        public string ThemePreference { get; set; } = "Auto"; // "Auto" | "Dark" | "Light"
        public string ActivePresetId { get; set; } = "sprint15";

        public Dictionary<string, int> MonitorScalePercent { get; set; } =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public List<TimeZoneSlot> TimeZones { get; set; } = new List<TimeZoneSlot>();
        public List<TimerPreset> TimerPresets { get; set; } = new List<TimerPreset>();
    }
}
