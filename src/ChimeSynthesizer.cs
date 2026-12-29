using System;
using System.IO;
using System.Runtime.InteropServices;

namespace TimePulse
{
    /// <summary>
    /// Zero-dependency in-memory 16-bit 44.1 kHz PCM WAV chime synthesizer
    /// played asynchronously via Win32 winmm.dll PlaySound.
    /// </summary>
    public static class ChimeSynthesizer
    {
        private const uint SndAsync = 0x0001;
        private const uint SndNoDefault = 0x0002;
        private const uint SndMemory = 0x0004;

        [DllImport("winmm.dll", SetLastError = false)]
        private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

        private static readonly object SyncLock = new object();
        private static IntPtr _unmanagedBuffer = IntPtr.Zero;

        public static void Play(string soundMode)
        {
            if (string.Equals(soundMode, "Off", StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                byte[] wav = GenerateWav(soundMode);
                lock (SyncLock)
                {
                    StopLocked();
                    IntPtr ptr = Marshal.AllocHGlobal(wav.Length);
                    Marshal.Copy(wav, 0, ptr, wav.Length);
                    _unmanagedBuffer = ptr;
                    if (!PlaySound(_unmanagedBuffer, IntPtr.Zero, SndMemory | SndAsync | SndNoDefault))
                    {
                        Marshal.FreeHGlobal(_unmanagedBuffer);
                        _unmanagedBuffer = IntPtr.Zero;
                    }
                }
            }
            catch { }
        }

        public static void Stop()
        {
            try
            {
                lock (SyncLock)
                {
                    StopLocked();
                }
            }
            catch { }
        }

        private static void StopLocked()
        {
            PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
            if (_unmanagedBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_unmanagedBuffer);
                _unmanagedBuffer = IntPtr.Zero;
            }
        }

        public static byte[] GenerateWav(string soundMode)
        {
            const int sampleRate = 44100;
            const short bitsPerSample = 16;
            const short channels = 1;

            double[] freqs = soundMode?.ToLowerInvariant() switch
            {
                "bell" => new[] { 659.25, 880.0 },
                "pulse" => new[] { 523.25, 523.25, 659.25 },
                _ => new[] { 587.33, 880.0 } // Chime (D5 -> A5)
            };

            double stepSec = 0.16;
            double noteDurSec = 0.42;
            double totalSec = (freqs.Length - 1) * stepSec + noteDurSec + 0.04;
            int totalSamples = (int)(sampleRate * totalSec);
            var mix = new double[totalSamples];

            for (int n = 0; n < freqs.Length; n++)
            {
                int startSample = (int)(n * stepSec * sampleRate);
                int noteSamples = (int)(noteDurSec * sampleRate);
                double f = freqs[n];

                for (int i = 0; i < noteSamples && (startSample + i) < totalSamples; i++)
                {
                    double t = (double)i / sampleRate;
                    double attack = Math.Min(1.0, t / 0.015);
                    double decay = Math.Exp(-t * 6.5);
                    double env = attack * decay;
                    double tone = Math.Sin(2.0 * Math.PI * f * t)
                                + 0.22 * Math.Sin(2.0 * Math.PI * (f * 2.0) * t);
                    mix[startSample + i] += tone * env * 0.32;
                }
            }

            int dataBytes = totalSamples * (bitsPerSample / 8) * channels;
            using var ms = new MemoryStream(44 + dataBytes);
            using var bw = new BinaryWriter(ms);

            // RIFF header
            bw.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            bw.Write(36 + dataBytes);
            bw.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });

            // fmt chunk
            bw.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            bw.Write(16); // PCM chunk size
            bw.Write((short)1); // PCM format
            bw.Write(channels);
            bw.Write(sampleRate);
            bw.Write(sampleRate * channels * (bitsPerSample / 8));
            bw.Write((short)(channels * (bitsPerSample / 8)));
            bw.Write(bitsPerSample);

            // data chunk
            bw.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            bw.Write(dataBytes);

            for (int i = 0; i < totalSamples; i++)
            {
                double clamped = Math.Clamp(mix[i], -0.95, 0.95);
                short pcm = (short)(clamped * short.MaxValue);
                bw.Write(pcm);
            }

            return ms.ToArray();
        }
    }
}
