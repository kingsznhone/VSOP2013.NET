// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using MemoryPack;

namespace VSOP2013
{
    internal static class VSOPData
    {
        public const double A1000 = 365250.0d;

        // TimeSpan.TicksPerDay * 365250 = 3.15576e17 is exact in double.
        private const double TicksPerMillennium = TimeSpan.TicksPerDay * A1000;

        // Low part of 2pi so that Math.Tau + TauLo carries ~107 bits.
        private const double TauLo = 2.4492935982947064e-16;

        public static readonly int BodyCount = Enum.GetValues<VSOPBody>().Max(b => (int)b) + 1;

        public static readonly int VariableCount = Enum.GetValues<VSOPVariable>().Max(v => (int)v) + 1;

        // Semi-major axis a0 (au) indexed by VSOPBody (index 0 = SUN unused); matches the constant term of A in VSOP2013.
        private static readonly double[] _semiMajorAxis =
        [
            0d,         // SUN (unused)
            0.387098d,  // MERCURY
            0.723330d,  // VENUS
            1.000001d,  // EMB
            1.523679d,  // MARS
            5.202603d,  // JUPITER
            9.554910d,  // SATURN
            19.218439d, // URANUS
            30.110416d, // NEPTUNE
            39.544617d, // PLUTO
        ];

        /// <summary>
        /// Loads the Brotli-compressed MemoryPack data file shipped next to the assembly.
        /// </summary>
        public static List<PlanetTable> Load()
        {
            string dataFilePath = Path.Combine(AppContext.BaseDirectory, "VSOP2013.BR");
            using FileStream fs = new(dataFilePath, FileMode.Open, FileAccess.Read);
            using BrotliStream bs = new(fs, CompressionMode.Decompress);
            using MemoryStream ms = new();
            bs.CopyTo(ms);
            return MemoryPackSerializer.Deserialize<List<PlanetTable>>(ms.ToArray())
                ?? throw new InvalidDataException("Failed to load VSOP2013 data.");
        }

        public static SimdMode ResolveMode(SimdMode mode)
        {
            return mode switch
            {
                SimdMode.Auto => Vector512.IsHardwareAccelerated ? SimdMode.Vector512
                    : Vector256.IsHardwareAccelerated ? SimdMode.Vector256
                    : Vector128.IsHardwareAccelerated ? SimdMode.Vector128
                    : SimdMode.Scalar,
                SimdMode.Scalar => SimdMode.Scalar,
                SimdMode.Vector128 when Vector128.IsHardwareAccelerated => mode,
                SimdMode.Vector256 when Vector256.IsHardwareAccelerated => mode,
                SimdMode.Vector512 when Vector512.IsHardwareAccelerated => mode,
                SimdMode.Vector128 or SimdMode.Vector256 or SimdMode.Vector512 =>
                    throw new PlatformNotSupportedException($"{mode} is not hardware accelerated on this machine."),
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
            };
        }

        /// <summary>
        /// Truncation tolerance in arcseconds for a preset <see cref="PrecisionMode"/>; 0 keeps the full series.
        /// </summary>
        public static double ToleranceArcsec(PrecisionMode precision) => precision switch
        {
            PrecisionMode.Full => 0d,
            PrecisionMode.High => 0.01d,
            PrecisionMode.Fast => 1d,
            PrecisionMode.UltraFast => 10d,
            PrecisionMode.Custom => throw new ArgumentOutOfRangeException(
                nameof(precision), precision,
                "Use Calculator.CreateBounded(...) for a custom tolerance or time horizon."),
            _ => throw new ArgumentOutOfRangeException(nameof(precision), precision, null),
        };

        /// <summary>
        /// Truncation budget of one elliptic variable: the tolerance in radians for L/K/H/Q/P,
        /// and the tolerance times the planet's semi-major axis a0 (in au) for A.
        /// </summary>
        public static double Budget(VSOPBody body, VSOPVariable variable, double toleranceArcsec)
        {
            double radians = toleranceArcsec * Math.PI / 648000d;
            return variable == VSOPVariable.A ? radians * _semiMajorAxis[(int)body] : radians;
        }

        /// <summary>
        /// Splits one power table: every term with frequency bb = 0 is polynomial in time, so
        /// S·sin(aa) + C·cos(aa) (simply C when aa = 0) is folded into the secular coefficient of
        /// <paramref name="power"/> using TwoSum (hi + lo carries the exact sum).
        /// Returns the periodic terms (bb != 0), in file order, and outputs how many secular terms were folded.
        /// </summary>
        public static Term[] SplitSecular(Term[] terms, int power, double[] secularHi, double[] secularLo, out int secularCount)
        {
            secularCount = 0;
            if (terms.Length == 0)
            {
                return [];
            }

            // Fast check for the common case where only a handful of terms have bb == 0.
            int count = 0;
            for (int i = 0; i < terms.Length; i++)
            {
                if (terms[i].bb == 0d)
                {
                    count++;
                }
            }

            if (count == 0)
            {
                return terms;
            }

            secularCount = count;
            Term[] periodic = new Term[terms.Length - count];
            int p = 0;
            for (int i = 0; i < terms.Length; i++)
            {
                ref readonly Term term = ref terms[i];
                if (term.bb == 0d)
                {
                    double x = term.aa == 0d
                        ? term.cc
                        : Math.FusedMultiplyAdd(term.ss, Math.Sin(term.aa), term.cc * Math.Cos(term.aa));
                    double hi = secularHi[power];
                    double s = hi + x;
                    double bp = s - hi;
                    secularLo[power] += (hi - (s - bp)) + (x - bp);
                    secularHi[power] = s;
                }
                else
                {
                    periodic[p++] = term;
                }
            }

            return periodic;
        }

        private readonly record struct TermCost(double Cost, int Power, int Index);

        /// <summary>
        /// Strict bounded truncation of the periodic terms of one variable across all powers of time.
        /// Over |t| &lt;= <paramref name="maxMillennia"/> a dropped term at power alpha changes the value by at most
        /// sqrt(S^2 + C^2) * maxMillennia^alpha. Terms are dropped in increasing order of worst-case contribution
        /// while the cumulative sum stays within <paramref name="budget"/>.
        /// </summary>
        public static Term[][] TruncateBounded(Term[][] periodic, double budget, double maxMillennia = 1d)
        {
            if (budget <= 0d)
            {
                return periodic;
            }

            int total = 0;
            for (int it = 0; it < periodic.Length; it++)
            {
                total += periodic[it].Length;
            }
            if (total == 0)
            {
                return periodic;
            }

            double[] tMaxPow = new double[periodic.Length];
            tMaxPow[0] = 1d;
            for (int it = 1; it < tMaxPow.Length; it++)
            {
                tMaxPow[it] = tMaxPow[it - 1] * maxMillennia;
            }

            TermCost[] costs = new TermCost[total];
            int k = 0;
            for (int it = 0; it < periodic.Length; it++)
            {
                Term[] terms = periodic[it];
                double scale = tMaxPow[it];
                for (int i = 0; i < terms.Length; i++)
                {
                    double amp = double.Hypot(terms[i].ss, terms[i].cc);
                    costs[k++] = new TermCost(amp * scale, it, i);
                }
            }

            Array.Sort(costs, static (x, y) => x.Cost.CompareTo(y.Cost));

            bool[][] dropped = new bool[periodic.Length][];
            for (int it = 0; it < periodic.Length; it++)
            {
                dropped[it] = new bool[periodic[it].Length];
            }

            int[] keptCounts = new int[periodic.Length];
            for (int it = 0; it < periodic.Length; it++)
            {
                keptCounts[it] = periodic[it].Length;
            }

            double sum = 0d;
            for (int i = 0; i < costs.Length; i++)
            {
                double next = sum + costs[i].Cost;
                if (!(next <= budget))
                {
                    break;
                }
                sum = next;
                dropped[costs[i].Power][costs[i].Index] = true;
                keptCounts[costs[i].Power]--;
            }

            Term[][] kept = new Term[periodic.Length][];
            for (int it = 0; it < periodic.Length; it++)
            {
                int count = keptCounts[it];
                if (count == periodic[it].Length)
                {
                    kept[it] = periodic[it];
                    continue;
                }
                if (count == 0)
                {
                    kept[it] = [];
                    continue;
                }

                Term[] src = periodic[it];
                bool[] drop = dropped[it];
                Term[] dst = new Term[count];
                int dstIdx = 0;
                for (int i = 0; i < src.Length; i++)
                {
                    if (!drop[i])
                    {
                        dst[dstIdx++] = src[i];
                    }
                }
                kept[it] = dst;
            }
            return kept;
        }

        /// <summary>
        /// Julian millennia since J2000 (TDB), plus the exact rounding error of the conversion.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Millennia(VSOPTime time, out double error)
        {
            long ticks = time.TDB.Ticks - VSOPTime.J2000Ticks;
            // |ticks| reaches ~3e17 per millennium, beyond 2^53: split into an exact hi + lo pair.
            double hi = ticks;
            double lo = ticks - (long)hi;
            double t = hi / TicksPerMillennium;
            // The remainder of a correctly rounded division is exact with FMA; both terms are small integers or below.
            error = (Math.FusedMultiplyAdd(-t, TicksPerMillennium, hi) + lo) / TicksPerMillennium;
            return t;
        }

        /// <summary>
        /// Evaluates the secular polynomial sum (hi[a] + lo[a])·t^a.
        /// For mean longitude (<paramref name="reduce"/> = true), the linear term (mean motion, up to ~2.6e4 rad/millennium)
        /// is reduced modulo 2pi without losing its low bits, keeping full double precision far from J2000.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Secular(double[] hi, double[] lo, double t, double tError, bool reduce)
        {
            double value = 0d;
            double tPow = 1d;
            for (int it = 0; it < hi.Length; it++, tPow *= t)
            {
                if (hi[it] == 0d && lo[it] == 0d)
                {
                    continue;
                }
                value += reduce && it == 1
                    ? LinearModTau(hi[it], t, tError) + lo[it] * t
                    : (hi[it] + lo[it]) * tPow;
            }
            return value;
        }

        /// <summary>
        /// Computes (freq * (t + tError)) mod 2pi in (-pi, pi] without losing the low bits of the product.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double LinearModTau(double freq, double t, double tError)
        {
            double p = freq * t;
            double e = Math.FusedMultiplyAdd(freq, t, -p) + freq * tError;
            double k = Math.Round(p / Math.Tau);
            double r = Math.FusedMultiplyAdd(-k, Math.Tau, p);
            r = Math.FusedMultiplyAdd(-k, TauLo, r);
            return r + e;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double NormalizeAngle(double angle) => (angle % Math.Tau + Math.Tau) % Math.Tau;
    }
}
