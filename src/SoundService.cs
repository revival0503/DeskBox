using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DeskBox
{
    /// <summary>
    /// Ultra-lightweight, zero-dependency physical-modeling UI micro-sound synthesizer.
    /// Uses 2nd-order resonant bandpass filtering + physical impact impulses to generate
    /// 10 distinct, tactile 44.1 kHz 16-bit acoustic clicks in RAM (~4-10 KB each), played
    /// asynchronously via Win32 PlaySound(SND_MEMORY | SND_ASYNC) with <0.1ms latency.
    /// </summary>
    public static class SoundService
    {
        [DllImport("winmm.dll", SetLastError = false)]
        private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

        private const uint SND_ASYNC = 0x0001;
        private const uint SND_NODEFAULT = 0x0002;
        private const uint SND_MEMORY = 0x0004;

        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, GCHandle> PinnedWavs = new Dictionary<string, GCHandle>(StringComparer.OrdinalIgnoreCase);

        public static void PlayLaunchSound(string preset)
        {
            if (string.IsNullOrEmpty(preset) || string.Equals(preset, "Off", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                IntPtr ptr = GetOrBuildWavPointer(preset);
                if (ptr != IntPtr.Zero)
                {
                    PlaySound(ptr, IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
                }
            }
            catch { }
        }

        private static IntPtr GetOrBuildWavPointer(string preset)
        {
            string key = NormalizePreset(preset);
            lock (SyncLock)
            {
                GCHandle handle;
                if (PinnedWavs.TryGetValue(key, out handle) && handle.IsAllocated)
                {
                    return handle.AddrOfPinnedObject();
                }

                byte[] wav = SynthesizePresetWav(key);
                if (wav == null || wav.Length == 0) return IntPtr.Zero;

                handle = GCHandle.Alloc(wav, GCHandleType.Pinned);
                PinnedWavs[key] = handle;
                return handle.AddrOfPinnedObject();
            }
        }

        private static string NormalizePreset(string preset)
        {
            if (string.IsNullOrEmpty(preset)) return "WaterDrop";
            string p = preset.Trim();
            if (string.Equals(p, "SoftTick", StringComparison.OrdinalIgnoreCase)) return "MechanicalSwitch";
            if (string.Equals(p, "Bubble", StringComparison.OrdinalIgnoreCase)) return "WaterDrop";
            string[] valid = new string[]
            {
                "MechanicalSwitch", "ThockKey", "SwitchSnap", "WoodTok", "CameraShutter",
                "MacPop", "Crystal", "WaterDrop", "CrispFlick", "ZenChime"
            };
            for (int i = 0; i < valid.Length; i++)
            {
                if (string.Equals(p, valid[i], StringComparison.OrdinalIgnoreCase)) return valid[i];
            }
            return "WaterDrop";
        }

        /// <summary>
        /// Simple 2nd-order resonant bandpass filter to turn short impulses into real wood/plastic/metal acoustics.
        /// </summary>
        private sealed class BiquadBandpass
        {
            private readonly double _b0, _b1, _b2, _a1, _a2;
            private double _x1, _x2, _y1, _y2;

            public BiquadBandpass(double sampleRate, double centerHz, double q)
            {
                double w0 = 2.0 * Math.PI * centerHz / sampleRate;
                double cosw = Math.Cos(w0);
                double sinw = Math.Sin(w0);
                double alpha = sinw / (2.0 * q);
                double a0 = 1.0 + alpha;
                _b0 = (alpha) / a0;
                _b1 = 0.0;
                _b2 = (-alpha) / a0;
                _a1 = (-2.0 * cosw) / a0;
                _a2 = (1.0 - alpha) / a0;
            }

            public double Process(double x)
            {
                double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x;
                _y2 = _y1; _y1 = y;
                return y;
            }
        }

        private static double NextNoise(ref uint rng)
        {
            rng = rng * 1664525u + 1013904223u;
            return ((double)(rng >> 16) / 32768.0) - 1.0;
        }

        private static byte[] SynthesizePresetWav(string key)
        {
            const int sr = 44100;
            double durSec = 0.055;
            if (key == "MechanicalSwitch") durSec = 0.044;
            else if (key == "ThockKey") durSec = 0.052;
            else if (key == "SwitchSnap") durSec = 0.048;
            else if (key == "WoodTok") durSec = 0.068;
            else if (key == "CameraShutter") durSec = 0.050;
            else if (key == "MacPop") durSec = 0.052;
            else if (key == "Crystal") durSec = 0.060;
            else if (key == "WaterDrop") durSec = 0.072;
            else if (key == "CrispFlick") durSec = 0.036;
            else if (key == "ZenChime") durSec = 0.145;

            int n = (int)(sr * durSec);
            double[] buf = new double[n];
            uint rng = 0x51A7F3C9u;

            if (key == "MechanicalSwitch")
            {
                // Tactile brown switch: 0ms crisp tactile leaf click + 7ms PBT bottom-out thump
                BiquadBandpass bpClick = new BiquadBandpass(sr, 2850, 3.2);
                BiquadBandpass bpBody  = new BiquadBandpass(sr, 420,  2.4);
                BiquadBandpass bpMid   = new BiquadBandpass(sr, 1180, 2.8);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double n1 = NextNoise(ref rng);
                    double imp1 = (t < 0.0022) ? (n1 * Math.Exp(-t * 1400.0)) : 0.0;
                    double t2 = t - 0.0068;
                    double imp2 = (t2 >= 0 && t2 < 0.0055) ? (n1 * Math.Exp(-t2 * 700.0) + Math.Sin(2 * Math.PI * 260 * t2) * Math.Exp(-t2 * 220.0) * 0.45) : 0.0;
                    double s = bpClick.Process(imp1 * 3.8) * 1.15
                             + bpMid.Process(imp2 * 2.4) * 0.85
                             + bpBody.Process(imp2 * 3.2) * 1.35;
                    buf[i] = s * 0.62;
                }
            }
            else if (key == "ThockKey")
            {
                // Creamy custom-keyboard PBT "thock" (warm hollow cavity + soft stem tap)
                BiquadBandpass bpLow  = new BiquadBandpass(sr, 295, 3.6);
                BiquadBandpass bpWood = new BiquadBandpass(sr, 760, 4.0);
                BiquadBandpass bpTop  = new BiquadBandpass(sr, 2100, 2.0);
                double ph = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double n1 = NextNoise(ref rng);
                    double imp = (t < 0.0038) ? n1 * Math.Exp(-t * 950.0) : 0.0;
                    double f = 220.0 + 210.0 * Math.Exp(-t * 190.0);
                    ph += 2.0 * Math.PI * f / sr;
                    double body = Math.Sin(ph) * Math.Exp(-t * 95.0) * 0.42;
                    buf[i] = (bpLow.Process(imp * 4.5) * 1.45 + bpWood.Process(imp * 3.2) * 1.15 + bpTop.Process(imp * 1.4) * 0.5 + body) * 0.55;
                }
            }
            else if (key == "SwitchSnap")
            {
                // Crisp Nintendo Switch Joy-Con double-part "k-clack" (~48ms)
                BiquadBandpass bp1 = new BiquadBandpass(sr, 1950, 4.5);
                BiquadBandpass bp2 = new BiquadBandpass(sr, 3300, 3.5);
                BiquadBandpass bp3 = new BiquadBandpass(sr, 640,  3.2);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double n1 = NextNoise(ref rng);
                    double impA = (t < 0.0018) ? n1 * Math.Exp(-t * 1800.0) : 0.0;
                    double tB = t - 0.011;
                    double impB = (tB >= 0 && tB < 0.0032) ? n1 * Math.Exp(-tB * 1200.0) : 0.0;
                    double s = bp1.Process(impA * 3.5 + impB * 4.8) * 1.2
                             + bp2.Process(impB * 3.6) * 0.9
                             + bp3.Process(impB * 3.0) * 1.1;
                    buf[i] = s * 0.65;
                }
            }
            else if (key == "WoodTok")
            {
                // Warm hollow rosewood block "tok" (organic, calm, zero harshness)
                BiquadBandpass bp1 = new BiquadBandpass(sr, 620,  11.0);
                BiquadBandpass bp2 = new BiquadBandpass(sr, 1290, 9.5);
                BiquadBandpass bp3 = new BiquadBandpass(sr, 2150, 5.0);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double imp = (t < 0.0020) ? (NextNoise(ref rng) * 0.6 + 0.5) * Math.Exp(-t * 1600.0) : 0.0;
                    buf[i] = (bp1.Process(imp * 6.0) * 1.35 + bp2.Process(imp * 3.8) * 0.78 + bp3.Process(imp * 1.6) * 0.35) * 0.52;
                }
            }
            else if (key == "CameraShutter")
            {
                // Crisp precision mechanical camera micro-shutter click
                BiquadBandpass bpMetal = new BiquadBandpass(sr, 4200, 2.5);
                BiquadBandpass bpSnap  = new BiquadBandpass(sr, 1550, 3.0);
                BiquadBandpass bpLow   = new BiquadBandpass(sr, 380,  2.2);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double n1 = NextNoise(ref rng);
                    double p1 = (t < 0.0025) ? n1 * Math.Exp(-t * 1300.0) : 0.0;
                    double t2 = t - 0.015;
                    double p2 = (t2 >= 0 && t2 < 0.0022) ? n1 * Math.Exp(-t2 * 1600.0) * 0.72 : 0.0;
                    buf[i] = (bpMetal.Process((p1 + p2) * 3.4) + bpSnap.Process((p1 + p2 * 0.8) * 2.8) + bpLow.Process(p1 * 2.6)) * 0.56;
                }
            }
            else if (key == "MacPop")
            {
                // Clean, punchy modern UI tactile "pop"
                double ph = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double att = Math.Min(1.0, t / 0.0014);
                    double env = att * Math.Exp(-t * 105.0);
                    double f = 330.0 + 620.0 * Math.Exp(-t * 185.0);
                    ph += 2.0 * Math.PI * f / sr;
                    double sub = Math.Sin(ph * 0.5) * 0.22;
                    buf[i] = (Math.Sin(ph) * 0.85 + sub) * env * 0.42;
                }
            }
            else if (key == "Crystal")
            {
                // Frosted glass pebble light tap (sparkling clean overtone + gentle body)
                BiquadBandpass bpGlass = new BiquadBandpass(sr, 2650, 14.0);
                BiquadBandpass bpBody  = new BiquadBandpass(sr, 980,  8.5);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double imp = (t < 0.0016) ? (NextNoise(ref rng) * 0.5 + 0.5) * Math.Exp(-t * 1800.0) : 0.0;
                    buf[i] = (bpBody.Process(imp * 5.2) * 1.15 + bpGlass.Process(imp * 4.5) * 0.75) * 0.50;
                }
            }
            else if (key == "WaterDrop")
            {
                // Natural crisp water droplet cavitation "bloop"
                double ph = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double u = (double)i / Math.Max(1, n - 1);
                    double env = Math.Sin(Math.PI * Math.Pow(u, 0.55)) * Math.Exp(-t * 38.0);
                    double f = 490.0 + 880.0 * (1.0 - Math.Exp(-t * 58.0));
                    ph += 2.0 * Math.PI * f / sr;
                    buf[i] = Math.Sin(ph) * env * 0.40;
                }
            }
            else if (key == "CrispFlick")
            {
                // Ultra-short dry organic card/pick flick (~36ms)
                BiquadBandpass bpHi  = new BiquadBandpass(sr, 3600, 1.8);
                BiquadBandpass bpMid = new BiquadBandpass(sr, 1250, 2.2);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double n1 = NextNoise(ref rng);
                    double env = (t < 0.0008 ? t / 0.0008 : 1.0) * Math.Exp(-t * 280.0);
                    buf[i] = (bpHi.Process(n1 * env * 2.4) + bpMid.Process(n1 * env * 2.2)) * 0.58;
                }
            }
            else // ZenChime
            {
                // Delicate minimalist chime micro-ding (~145ms)
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / sr;
                    double att = Math.Min(1.0, t / 0.0025);
                    double e1 = att * Math.Exp(-t * 28.0);
                    double e2 = att * Math.Exp(-t * 52.0);
                    double e3 = att * Math.Exp(-t * 95.0);
                    double s = Math.Sin(2 * Math.PI * 1318.5 * t) * 0.62 * e1
                             + Math.Sin(2 * Math.PI * 2637.0 * t) * 0.28 * e2
                             + Math.Sin(2 * Math.PI * 3951.1 * t) * 0.12 * e3;
                    buf[i] = s * 0.30;
                }
            }

            // Normalize peak softly to tasteful UI ceiling (0.42) + zero-crossing tail fade
            double peak = 0.001;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Abs(buf[i]);
                if (a > peak) peak = a;
            }
            double gain = Math.Min(1.0, 0.44 / peak);
            if (peak < 0.25) gain = 0.36 / peak;

            short[] pcm = new short[n];
            int fadeLen = Math.Min(180, n / 4);
            for (int i = 0; i < n; i++)
            {
                double s = buf[i] * gain;
                if (i > n - fadeLen)
                {
                    s *= (double)(n - 1 - i) / (double)fadeLen;
                }
                int s16 = (int)Math.Round(Math.Max(-0.98, Math.Min(0.98, s)) * 32767.0);
                pcm[i] = (short)s16;
            }

            return EncodeMonoPcm16Wav(pcm, sr);
        }

        private static byte[] EncodeMonoPcm16Wav(short[] pcm, int sampleRate)
        {
            int dataBytes = pcm.Length * 2;
            using (MemoryStream ms = new MemoryStream(44 + dataBytes))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((byte)'R'); bw.Write((byte)'I'); bw.Write((byte)'F'); bw.Write((byte)'F');
                bw.Write(36 + dataBytes);
                bw.Write((byte)'W'); bw.Write((byte)'A'); bw.Write((byte)'V'); bw.Write((byte)'E');
                bw.Write((byte)'f'); bw.Write((byte)'m'); bw.Write((byte)'t'); bw.Write((byte)' ');
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write((byte)'d'); bw.Write((byte)'a'); bw.Write((byte)'t'); bw.Write((byte)'a');
                bw.Write(dataBytes);
                for (int i = 0; i < pcm.Length; i++)
                {
                    bw.Write(pcm[i]);
                }
                return ms.ToArray();
            }
        }
    }
}
