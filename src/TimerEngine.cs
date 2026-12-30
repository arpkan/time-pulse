using System;

namespace TimePulse
{
    /// <summary>
    /// Drift-free UTC wall-clock productivity timer engine with v1.4 proportional
    /// smooth RGB color interpolation (no fixed 60-second red cutoff) and Pomodoro support.
    /// </summary>
    public sealed class TimerEngine
    {
        private readonly record struct ColorStop(double Ratio, byte R, byte G, byte B);

        // Proportional RGB anchors (v1.4 Spec §3.2):
        // 100%..55% Emerald -> 38% Cyan -> 22% Amber -> <=8% Coral/Red
        private static readonly ColorStop[] DarkStops =
        {
            new ColorStop(1.00, 0x6E, 0xE7, 0xB7), // #6EE7B7 Emerald
            new ColorStop(0.55, 0x6E, 0xE7, 0xB7),
            new ColorStop(0.38, 0x60, 0xCD, 0xFF), // #60CDFF Cyan
            new ColorStop(0.22, 0xFB, 0xBF, 0x24), // #FBBF24 Amber
            new ColorStop(0.08, 0xF8, 0x71, 0x71), // #F87171 Coral/Red
            new ColorStop(0.00, 0xF8, 0x71, 0x71)
        };

        private static readonly ColorStop[] LightStops =
        {
            new ColorStop(1.00, 0x0F, 0x7B, 0x4C), // #0F7B4C Emerald
            new ColorStop(0.55, 0x0F, 0x7B, 0x4C),
            new ColorStop(0.38, 0x00, 0x67, 0xC0), // #0067C0 Cyan
            new ColorStop(0.22, 0xB4, 0x53, 0x09), // #B45309 Amber
            new ColorStop(0.08, 0xC4, 0x2B, 0x1C), // #C42B1C Coral/Red
            new ColorStop(0.00, 0xC4, 0x2B, 0x1C)
        };

        private TimerPreset _activePreset;
        private TimerStatus _status = TimerStatus.Idle;
        private TimerPhase _phase = TimerPhase.Focus;
        private int _currentCycle = 1;
        private int _totalSeconds;
        private TimeSpan _remaining;
        private DateTimeOffset? _targetEndUtc;
        private DateTimeOffset? _completedUtc;

        public event Action<TimerPreset, TimerPhase>? PhaseCompleted;

        public TimerEngine(TimerPreset initialPreset)
        {
            _activePreset = initialPreset.Clone();
            _totalSeconds = Math.Max(10, _activePreset.DurationSeconds);
            _remaining = TimeSpan.FromSeconds(_totalSeconds);
        }

        public TimerPreset ActivePreset => _activePreset;
        public TimerStatus Status => _status;

        public void LoadPreset(TimerPreset preset, bool autoStart, DateTimeOffset? utcNow = null)
        {
            _activePreset = preset.Clone();
            _phase = TimerPhase.Focus;
            _currentCycle = 1;
            _totalSeconds = Math.Max(10, _activePreset.DurationSeconds);
            _remaining = TimeSpan.FromSeconds(_totalSeconds);
            _completedUtc = null;

            if (autoStart)
            {
                var now = utcNow ?? DateTimeOffset.UtcNow;
                _status = TimerStatus.Running;
                _targetEndUtc = now.Add(_remaining);
            }
            else
            {
                _status = TimerStatus.Idle;
                _targetEndUtc = null;
            }
        }

        public void StartOrResume(DateTimeOffset? utcNow = null)
        {
            var now = utcNow ?? DateTimeOffset.UtcNow;
            if (_status == TimerStatus.Done)
            {
                LoadPreset(_activePreset, autoStart: true, utcNow: now);
                return;
            }
            if (_status == TimerStatus.Running) return;
            if (_remaining <= TimeSpan.Zero) _remaining = TimeSpan.FromSeconds(_totalSeconds);
            _status = TimerStatus.Running;
            _targetEndUtc = now.Add(_remaining);
        }

        public void Pause(DateTimeOffset? utcNow = null)
        {
            if (_status != TimerStatus.Running) return;
            Tick(utcNow);
            if (_status == TimerStatus.Running)
            {
                _status = TimerStatus.Paused;
                _targetEndUtc = null;
            }
        }

        public void ToggleStartPause(DateTimeOffset? utcNow = null)
        {
            if (_status == TimerStatus.Running) Pause(utcNow);
            else StartOrResume(utcNow);
        }

        public void Reset()
        {
            _status = TimerStatus.Idle;
            _phase = TimerPhase.Focus;
            _currentCycle = 1;
            _totalSeconds = Math.Max(10, _activePreset.DurationSeconds);
            _remaining = TimeSpan.FromSeconds(_totalSeconds);
            _targetEndUtc = null;
            _completedUtc = null;
        }

        public void Extend(int addSeconds, DateTimeOffset? utcNow = null)
        {
            if (addSeconds <= 0) return;
            var now = utcNow ?? DateTimeOffset.UtcNow;
            if (_status == TimerStatus.Done)
            {
                _status = TimerStatus.Running;
                _totalSeconds = addSeconds;
                _remaining = TimeSpan.FromSeconds(addSeconds);
                _targetEndUtc = now.Add(_remaining);
                _completedUtc = null;
            }
            else
            {
                _totalSeconds += addSeconds;
                _remaining = _remaining.Add(TimeSpan.FromSeconds(addSeconds));
                if (_status == TimerStatus.Running && _targetEndUtc.HasValue)
                    _targetEndUtc = _targetEndUtc.Value.AddSeconds(addSeconds);
            }
        }

        public void Adjust(int deltaSeconds, DateTimeOffset? utcNow = null)
        {
            if (deltaSeconds == 0) return;
            if (deltaSeconds > 0)
            {
                Extend(deltaSeconds, utcNow);
                return;
            }
            if (_status == TimerStatus.Done) return;

            var now = utcNow ?? DateTimeOffset.UtcNow;
            TimeSpan currentRem = (_status == TimerStatus.Running && _targetEndUtc.HasValue)
                ? (_targetEndUtc.Value - now)
                : _remaining;
            if (currentRem < TimeSpan.Zero) currentRem = TimeSpan.Zero;

            double nextSec = Math.Max(10.0, currentRem.TotalSeconds + deltaSeconds);
            _remaining = TimeSpan.FromSeconds(nextSec);

            if (_status == TimerStatus.Idle)
            {
                _totalSeconds = Math.Max(10, (int)Math.Ceiling(nextSec));
            }
            else
            {
                _totalSeconds = Math.Max(_totalSeconds, (int)Math.Ceiling(nextSec));
                if (_status == TimerStatus.Running && _targetEndUtc.HasValue)
                    _targetEndUtc = now.Add(_remaining);
            }
        }

        public bool Tick(DateTimeOffset? utcNow = null)
        {
            var now = utcNow ?? DateTimeOffset.UtcNow;
            if (_status != TimerStatus.Running || !_targetEndUtc.HasValue) return false;

            var rem = _targetEndUtc.Value - now;
            if (rem > TimeSpan.Zero)
            {
                _remaining = rem;
                return false;
            }

            // Phase finished
            var finishedPhase = _phase;
            if (_activePreset.BreakSeconds > 0 && _activePreset.Cycles > 1)
            {
                if (_phase == TimerPhase.Focus && _currentCycle < _activePreset.Cycles)
                {
                    _phase = TimerPhase.Break;
                    _totalSeconds = _activePreset.BreakSeconds;
                    _remaining = TimeSpan.FromSeconds(_totalSeconds);
                    _targetEndUtc = now.Add(_remaining);
                    PhaseCompleted?.Invoke(_activePreset, finishedPhase);
                    return true;
                }
                if (_phase == TimerPhase.Break)
                {
                    _phase = TimerPhase.Focus;
                    _currentCycle++;
                    _totalSeconds = _activePreset.DurationSeconds;
                    _remaining = TimeSpan.FromSeconds(_totalSeconds);
                    _targetEndUtc = now.Add(_remaining);
                    PhaseCompleted?.Invoke(_activePreset, finishedPhase);
                    return true;
                }
            }

            _remaining = TimeSpan.Zero;
            _status = TimerStatus.Done;
            _targetEndUtc = null;
            _completedUtc = now;
            PhaseCompleted?.Invoke(_activePreset, finishedPhase);
            return true;
        }

        public TimerStateSnapshot GetSnapshot(DateTimeOffset? utcNow = null)
        {
            var now = utcNow ?? DateTimeOffset.UtcNow;
            double remDouble = _status == TimerStatus.Running && _targetEndUtc.HasValue
                ? Math.Max(0.0, (_targetEndUtc.Value - now).TotalSeconds)
                : Math.Max(0.0, _remaining.TotalSeconds);

            int remCeil = _status == TimerStatus.Done ? 0 : (int)Math.Ceiling(remDouble - 0.001);
            if (_status == TimerStatus.Idle) remCeil = _totalSeconds;
            remCeil = Math.Max(0, remCeil);

            double ratio = _totalSeconds > 0 ? Math.Clamp(remDouble / _totalSeconds, 0.0, 1.0) : 0.0;
            int overtime = _status == TimerStatus.Done && _completedUtc.HasValue
                ? Math.Max(0, (int)Math.Floor((now - _completedUtc.Value).TotalSeconds))
                : 0;

            return new TimerStateSnapshot
            {
                PresetId = _activePreset.Id,
                PresetName = _activePreset.Name,
                Status = _status,
                Phase = _phase,
                CurrentCycle = _currentCycle,
                TotalCycles = Math.Max(1, _activePreset.Cycles),
                TotalSeconds = _totalSeconds,
                RemainingSeconds = remCeil,
                RemainingRatio = ratio,
                OvertimeSeconds = overtime
            };
        }

        public static int ComputePulseThresholdSeconds(int totalSeconds)
        {
            int raw = (int)Math.Round(Math.Max(1, totalSeconds) * 0.05, MidpointRounding.AwayFromZero);
            return Math.Clamp(raw, 3, 15);
        }

        public static (byte R, byte G, byte B) InterpolateRgb(double remainingRatio, bool isLight)
        {
            var stops = isLight ? LightStops : DarkStops;
            double clamped = Math.Clamp(remainingRatio, 0.0, 1.0);
            for (int i = 0; i < stops.Length - 1; i++)
            {
                var hi = stops[i];
                var lo = stops[i + 1];
                if (clamped <= hi.Ratio && clamped >= lo.Ratio)
                {
                    double span = hi.Ratio - lo.Ratio;
                    double t = span > 0 ? (hi.Ratio - clamped) / span : 0.0;
                    byte r = (byte)Math.Round(hi.R + (lo.R - hi.R) * t);
                    byte g = (byte)Math.Round(hi.G + (lo.G - hi.G) * t);
                    byte b = (byte)Math.Round(hi.B + (lo.B - hi.B) * t);
                    return (r, g, b);
                }
            }
            var last = stops[^1];
            return (last.R, last.G, last.B);
        }

        public static TimerVisualColor EvaluateVisualColor(TimerStateSnapshot snap, bool isLight)
        {
            byte fillAlpha = isLight ? (byte)0x1F : (byte)0x29; // ~12% light / ~16% dark

            if (snap.Status == TimerStatus.Done)
            {
                return isLight
                    ? new TimerVisualColor { R = 0xC4, G = 0x2B, B = 0x1C, FillAlpha = fillAlpha, Pulse = true, TierLabel = "Done" }
                    : new TimerVisualColor { R = 0xF8, G = 0x71, B = 0x71, FillAlpha = fillAlpha, Pulse = true, TierLabel = "Done" };
            }
            if (snap.Status == TimerStatus.Paused)
            {
                return isLight
                    ? new TimerVisualColor { R = 0xB4, G = 0x53, B = 0x09, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Paused" }
                    : new TimerVisualColor { R = 0xFB, G = 0xBF, B = 0x24, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Paused" };
            }
            if (snap.Status == TimerStatus.Idle)
            {
                return isLight
                    ? new TimerVisualColor { R = 0x00, G = 0x67, B = 0xC0, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Ready" }
                    : new TimerVisualColor { R = 0x60, G = 0xCD, B = 0xFF, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Ready" };
            }
            if (snap.Phase == TimerPhase.Break)
            {
                return isLight
                    ? new TimerVisualColor { R = 0x0F, G = 0x7B, B = 0x4C, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Break" }
                    : new TimerVisualColor { R = 0x6E, G = 0xE7, B = 0xB7, FillAlpha = fillAlpha, Pulse = false, TierLabel = "Break" };
            }

            var (r, g, b) = InterpolateRgb(snap.RemainingRatio, isLight);
            int pulseSec = ComputePulseThresholdSeconds(snap.TotalSeconds);
            string tier = snap.RemainingRatio <= 0.10 ? "Final"
                        : snap.RemainingRatio <= 0.25 ? "Wrap up"
                        : snap.RemainingRatio <= 0.50 ? "Halfway"
                        : "Focus";

            return new TimerVisualColor
            {
                R = r,
                G = g,
                B = b,
                FillAlpha = fillAlpha,
                Pulse = snap.RemainingSeconds <= pulseSec,
                TierLabel = tier
            };
        }

        public static string FormatCountdown(int seconds)
        {
            int s = Math.Max(0, seconds);
            int hrs = s / 3600;
            int mins = (s % 3600) / 60;
            int rem = s % 60;
            return hrs > 0
                ? $"{hrs}:{mins:D2}:{rem:D2}"
                : $"{mins:D2}:{rem:D2}";
        }
    }
}
