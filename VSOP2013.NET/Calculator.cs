// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace VSOP2013
{
    /// <summary>
    /// Double precision VSOP2013 calculator. <see cref="PrecisionMode.Full"/> reproduces the official
    /// VSOP2013.ctl reference values to 1e-10; bounded precision modes (<see cref="PrecisionMode.High"/>,
    /// <see cref="PrecisionMode.Fast"/>, <see cref="PrecisionMode.UltraFast"/>, or <see cref="CreateBounded"/>)
    /// drop periodic terms with a guaranteed per-variable error bound while preserving all secular terms.
    /// </summary>
    /// <remarks>
    /// Instances are read-only after construction and safe to share across threads.
    /// </remarks>
    public sealed class Calculator
    {
        /// <summary>
        /// One power table stored as SoA arrays, zero padded to the selected vector width.
        /// </summary>
        private sealed class PowerSoA(double[] ss, double[] cc, double[] aa, double[] bb)
        {
            public readonly double[] SS = ss;
            public readonly double[] CC = cc;
            public readonly double[] AA = aa;
            public readonly double[] BB = bb;
        }

        /// <summary>
        /// One elliptic variable: periodic power tables (bb != 0) and the secular polynomial (bb = 0 terms).
        /// </summary>
        private sealed class VariableSoA(PowerSoA?[] powers, double[] secular, double[] secularLo)
        {
            /// <summary>Periodic terms per power of t; null entries are empty.</summary>
            public readonly PowerSoA?[] Powers = powers;

            /// <summary>Secular coefficient per power of t (high part).</summary>
            public readonly double[] Secular = secular;

            /// <summary>Rounding error of <see cref="Secular"/>, so that Secular + SecularLo is the exact sum.</summary>
            public readonly double[] SecularLo = secularLo;
        }

        // Below this per-body periodic term count, thread-pool dispatch in GetPlanetPosition costs more than sequential evaluation.
        private const int ParallelTermThreshold = 4_096;

        // [body] -> [variable] (1-indexed by VSOPVariable). Null for bodies without data (SUN).
        private readonly VariableSoA[]?[] _tables;

        private readonly bool[] _parallelBodies;

        private readonly int _lanes;

        /// <summary>
        /// Vector width actually used by this instance after hardware detection.
        /// </summary>
        public SimdMode Mode { get; }

        /// <summary>
        /// Precision preset used by this instance, or <see cref="PrecisionMode.Custom"/> for <see cref="CreateBounded"/>.
        /// </summary>
        public PrecisionMode Precision { get; }

        /// <summary>
        /// Bounded truncation tolerance in arcseconds (0 for <see cref="PrecisionMode.Full"/>).
        /// </summary>
        public double ToleranceArcsec { get; }

        /// <summary>
        /// Half-width in Julian millennia around J2000 over which the bounded truncation error holds
        /// (<see cref="double.PositiveInfinity"/> for <see cref="PrecisionMode.Full"/>).
        /// </summary>
        public double MaxMillennia { get; }

        /// <summary>
        /// Number of periodic terms kept across all planets and variables (without SIMD padding), for diagnostics.
        /// </summary>
        internal int PeriodicTermCount { get; }

        /// <summary>
        /// Number of secular terms folded across all planets and variables, for diagnostics.
        /// </summary>
        internal int SecularTermCount { get; }

        /// <summary>
        /// Creates a full precision calculator with the widest accelerated vector width.
        /// </summary>
        public Calculator() : this(SimdMode.Auto, PrecisionMode.Full)
        {
        }

        /// <summary>
        /// Creates a calculator using the specified vector width and bounded precision preset.
        /// </summary>
        /// <param name="mode">Vector width; <see cref="SimdMode.Auto"/> picks the widest accelerated width.</param>
        /// <param name="precision">
        /// <see cref="PrecisionMode.Full"/> (default) evaluates the full series.
        /// <see cref="PrecisionMode.High"/> (0.01"), <see cref="PrecisionMode.Fast"/> (1") and
        /// <see cref="PrecisionMode.UltraFast"/> (10") drop periodic terms while bounding the truncation error
        /// over |t - J2000| &lt;= 1000 years.
        /// </param>
        /// <exception cref="PlatformNotSupportedException">The requested width is not hardware accelerated.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="precision"/> is not a valid preset.</exception>
        public Calculator(SimdMode mode, PrecisionMode precision = PrecisionMode.Full)
            : this(
                mode,
                precision,
                toleranceArcsec: VSOPData.ToleranceArcsec(precision),
                maxMillennia: precision == PrecisionMode.Full ? double.PositiveInfinity : 1d)
        {
        }

        /// <summary>
        /// Creates a calculator with a custom bounded truncation tolerance and validity horizon.
        /// </summary>
        /// <param name="toleranceArcsec">
        /// Maximum truncation error in arcseconds (0 keeps the full series). The budget is the tolerance in radians
        /// for L/K/H/Q/P and the tolerance times the planet's semi-major axis a0 (in au) for A.
        /// </param>
        /// <param name="mode">Vector width; <see cref="SimdMode.Auto"/> picks the widest accelerated width.</param>
        /// <param name="maxMillennia">
        /// Validity horizon in Julian millennia around J2000 (e.g. 1 for +-1000 years, 2 for +-2000 years, 6 for +-6000 years).
        /// Each periodic term at power alpha is weighted by maxMillennia^alpha when bounding the dropped sum.
        /// </param>
        /// <exception cref="PlatformNotSupportedException">The requested width is not hardware accelerated.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="toleranceArcsec"/> is negative or not finite, or <paramref name="maxMillennia"/> is not positive and finite.
        /// </exception>
        public static Calculator CreateBounded(double toleranceArcsec, SimdMode mode = SimdMode.Auto, double maxMillennia = 1d)
        {
            if (!double.IsFinite(toleranceArcsec) || toleranceArcsec < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(toleranceArcsec), toleranceArcsec, "Tolerance must be a finite, non-negative value.");
            }
            if (!double.IsFinite(maxMillennia) || maxMillennia <= 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(maxMillennia), maxMillennia, "MaxMillennia must be a finite, positive value.");
            }

            return toleranceArcsec == 0d
                ? new Calculator(mode, PrecisionMode.Full)
                : new Calculator(mode, PrecisionMode.Custom, toleranceArcsec, maxMillennia);
        }

        private Calculator(SimdMode mode, PrecisionMode precision, double toleranceArcsec, double maxMillennia)
        {
            Mode = VSOPData.ResolveMode(mode);
            Precision = precision;
            ToleranceArcsec = toleranceArcsec;
            MaxMillennia = maxMillennia;
            _lanes = Mode switch
            {
                SimdMode.Vector512 => Vector512<double>.Count,
                SimdMode.Vector256 => Vector256<double>.Count,
                SimdMode.Vector128 => Vector128<double>.Count,
                _ => 1,
            };

            List<PlanetTable> planets = VSOPData.Load();
            _tables = new VariableSoA[]?[VSOPData.BodyCount];
            _parallelBodies = new bool[VSOPData.BodyCount];

            int totalPeriodic = 0;
            int totalSecular = 0;

            Parallel.ForEach(planets, planet =>
            {
                int bodyIndex = (int)planet.Body;
                VariableSoA[] variables = new VariableSoA[VSOPData.VariableCount];
                int bodyPeriodic = 0;
                int bodySecular = 0;

                foreach (VariableTable variable in planet.variables.Values)
                {
                    PowerTable[] powers = variable.PowerTables ?? [];
                    double[] secular = new double[powers.Length];
                    double[] secularLo = new double[powers.Length];
                    Term[][] periodic = new Term[powers.Length][];

                    for (int it = 0; it < powers.Length; it++)
                    {
                        periodic[it] = VSOPData.SplitSecular(powers[it]?.Terms ?? [], it, secular, secularLo, out int secCount);
                        bodySecular += secCount;
                    }

                    Term[][] kept = toleranceArcsec > 0d
                        ? VSOPData.TruncateBounded(periodic, VSOPData.Budget(planet.Body, variable.Variable, toleranceArcsec), maxMillennia)
                        : periodic;

                    PowerSoA?[] soa = new PowerSoA?[kept.Length];
                    for (int it = 0; it < kept.Length; it++)
                    {
                        Term[] terms = kept[it];
                        if (terms.Length == 0)
                        {
                            continue;
                        }

                        bodyPeriodic += terms.Length;
                        int len = terms.Length;
                        // Zero padding (ss = cc = 0) contributes exactly 0, so the SIMD loop needs no scalar tail.
                        int padded = (len + _lanes - 1) / _lanes * _lanes;
                        double[] ss = new double[padded];
                        double[] cc = new double[padded];
                        double[] aa = new double[padded];
                        double[] bb = new double[padded];
                        for (int i = 0; i < len; i++)
                        {
                            ref readonly Term term = ref terms[i];
                            ss[i] = term.ss;
                            cc[i] = term.cc;
                            aa[i] = term.aa;
                            bb[i] = term.bb;
                        }
                        soa[it] = new PowerSoA(ss, cc, aa, bb);
                    }

                    variables[(int)variable.Variable] = new VariableSoA(soa, secular, secularLo);
                }

                _tables[bodyIndex] = variables;
                _parallelBodies[bodyIndex] = bodyPeriodic >= ParallelTermThreshold;
                Interlocked.Add(ref totalPeriodic, bodyPeriodic);
                Interlocked.Add(ref totalSecular, bodySecular);
            });

            PeriodicTermCount = totalPeriodic;
            SecularTermCount = totalSecular;
        }

        /// <summary>
        /// Calculates the six elliptic elements of a body; heavy series are evaluated in parallel across elements.
        /// </summary>
        /// <param name="body">Planet.</param>
        /// <param name="time">Time of evaluation.</param>
        /// <returns>Elliptic elements in the dynamical frame J2000.</returns>
        public VSOPResult_ELL GetPlanetPosition(VSOPBody body, VSOPTime time)
        {
            int bodyIndex = (int)body;
            VariableSoA[]? variables = (uint)bodyIndex < (uint)_tables.Length ? _tables[bodyIndex] : null;
            if (variables is null)
            {
                throw new ArgumentOutOfRangeException(nameof(body), body, "Planet data is not available for the specified body.");
            }

            double tj = VSOPData.Millennia(time, out double tjError);
            double[] ell = new double[6];
            if (_parallelBodies[bodyIndex])
            {
                Parallel.For(0, 6, i =>
                {
                    ell[i] = EvaluateVariable(variables[i + 1], isLongitude: i == (int)VSOPVariable.L - 1, tj, tjError);
                });
            }
            else
            {
                for (int i = 0; i < 6; i++)
                {
                    ell[i] = EvaluateVariable(variables[i + 1], isLongitude: i == (int)VSOPVariable.L - 1, tj, tjError);
                }
            }
            return new VSOPResult_ELL(body, time, ell, ReferenceFrame.DynamicalJ2000);
        }

        /// <summary>
        /// Runs <see cref="GetPlanetPosition"/> on the thread pool.
        /// </summary>
        public ValueTask<VSOPResult_ELL> GetPlanetPositionAsync(VSOPBody body, VSOPTime time)
        {
            return new ValueTask<VSOPResult_ELL>(Task.Run(() => GetPlanetPosition(body, time)));
        }

        /// <summary>
        /// Calculates a single elliptic element.
        /// </summary>
        /// <param name="body">Planet.</param>
        /// <param name="variable">Element to compute (A/L/K/H/Q/P).</param>
        /// <param name="time">Time of evaluation.</param>
        /// <returns>The element value; L is normalized to [0, 2pi).</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double GetVariable(VSOPBody body, VSOPVariable variable, VSOPTime time)
        {
            int bodyIndex = (int)body;
            VariableSoA[]? variables = (uint)bodyIndex < (uint)_tables.Length ? _tables[bodyIndex] : null;
            if (variables is null)
            {
                throw new ArgumentOutOfRangeException(nameof(body), body, "Planet data is not available for the specified body.");
            }

            int varIndex = (int)variable;
            if ((uint)(varIndex - 1) >= 6u)
            {
                throw new ArgumentOutOfRangeException(nameof(variable), variable, null);
            }

            double tj = VSOPData.Millennia(time, out double tjError);
            return EvaluateVariable(variables[varIndex], isLongitude: variable == VSOPVariable.L, tj, tjError);
        }

        /// <summary>
        /// Runs <see cref="GetVariable"/> on the thread pool.
        /// </summary>
        public ValueTask<double> GetVariableAsync(VSOPBody body, VSOPVariable variable, VSOPTime time)
        {
            return new ValueTask<double>(Task.Run(() => GetVariable(body, variable, time)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double EvaluateVariable(VariableSoA variable, bool isLongitude, double tj, double tjError)
        {
            double periodic = Mode switch
            {
                SimdMode.Vector512 => CalculateV512(variable.Powers, tj),
                SimdMode.Vector256 => CalculateV256(variable.Powers, tj),
                SimdMode.Vector128 => CalculateV128(variable.Powers, tj),
                _ => CalculateScalar(variable.Powers, tj),
            };

            double result = periodic + VSOPData.Secular(variable.Secular, variable.SecularLo, tj, tjError, reduce: isLongitude);
            return isLongitude ? VSOPData.NormalizeAngle(result) : result;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static double CalculateScalar(PowerSoA?[] powers, double tj)
        {
            double tPow = 1d;
            double result = 0d;
            for (int it = 0; it < powers.Length; it++, tPow *= tj)
            {
                PowerSoA? power = powers[it];
                if (power is null)
                {
                    continue;
                }

                double[] ss = power.SS;
                double[] cc = power.CC;
                double[] aa = power.AA;
                double[] bb = power.BB;
                double sum = 0d;
                for (int n = 0; n < aa.Length; n++)
                {
                    double u = Math.FusedMultiplyAdd(bb[n], tj, aa[n]);
                    (double su, double cu) = Math.SinCos(u);
                    sum += Math.FusedMultiplyAdd(ss[n], su, cc[n] * cu);
                }
                result = Math.FusedMultiplyAdd(tPow, sum, result);
            }
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static double CalculateV512(PowerSoA?[] powers, double tj)
        {
            Vector512<double> vtj = Vector512.Create(tj);
            double tPow = 1d;
            double result = 0d;
            for (int it = 0; it < powers.Length; it++, tPow *= tj)
            {
                PowerSoA? power = powers[it];
                if (power is null)
                {
                    continue;
                }

                int len = power.AA.Length;
                ref double ss = ref MemoryMarshal.GetArrayDataReference(power.SS);
                ref double cc = ref MemoryMarshal.GetArrayDataReference(power.CC);
                ref double aa = ref MemoryMarshal.GetArrayDataReference(power.AA);
                ref double bb = ref MemoryMarshal.GetArrayDataReference(power.BB);
                Vector512<double> acc = Vector512<double>.Zero;
                for (int n = 0; n < len; n += Vector512<double>.Count)
                {
                    Vector512<double> u = Vector512.FusedMultiplyAdd(Vector512.LoadUnsafe(ref bb, (nuint)n), vtj, Vector512.LoadUnsafe(ref aa, (nuint)n));
                    (Vector512<double> su, Vector512<double> cu) = Vector512.SinCos(u);
                    acc += Vector512.FusedMultiplyAdd(Vector512.LoadUnsafe(ref ss, (nuint)n), su, Vector512.LoadUnsafe(ref cc, (nuint)n) * cu);
                }
                result = Math.FusedMultiplyAdd(tPow, Vector512.Sum(acc), result);
            }
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static double CalculateV256(PowerSoA?[] powers, double tj)
        {
            Vector256<double> vtj = Vector256.Create(tj);
            double tPow = 1d;
            double result = 0d;
            for (int it = 0; it < powers.Length; it++, tPow *= tj)
            {
                PowerSoA? power = powers[it];
                if (power is null)
                {
                    continue;
                }

                int len = power.AA.Length;
                ref double ss = ref MemoryMarshal.GetArrayDataReference(power.SS);
                ref double cc = ref MemoryMarshal.GetArrayDataReference(power.CC);
                ref double aa = ref MemoryMarshal.GetArrayDataReference(power.AA);
                ref double bb = ref MemoryMarshal.GetArrayDataReference(power.BB);
                Vector256<double> acc = Vector256<double>.Zero;
                for (int n = 0; n < len; n += Vector256<double>.Count)
                {
                    Vector256<double> u = Vector256.FusedMultiplyAdd(Vector256.LoadUnsafe(ref bb, (nuint)n), vtj, Vector256.LoadUnsafe(ref aa, (nuint)n));
                    (Vector256<double> su, Vector256<double> cu) = Vector256.SinCos(u);
                    acc += Vector256.FusedMultiplyAdd(Vector256.LoadUnsafe(ref ss, (nuint)n), su, Vector256.LoadUnsafe(ref cc, (nuint)n) * cu);
                }
                result = Math.FusedMultiplyAdd(tPow, Vector256.Sum(acc), result);
            }
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static double CalculateV128(PowerSoA?[] powers, double tj)
        {
            Vector128<double> vtj = Vector128.Create(tj);
            double tPow = 1d;
            double result = 0d;
            for (int it = 0; it < powers.Length; it++, tPow *= tj)
            {
                PowerSoA? power = powers[it];
                if (power is null)
                {
                    continue;
                }

                int len = power.AA.Length;
                ref double ss = ref MemoryMarshal.GetArrayDataReference(power.SS);
                ref double cc = ref MemoryMarshal.GetArrayDataReference(power.CC);
                ref double aa = ref MemoryMarshal.GetArrayDataReference(power.AA);
                ref double bb = ref MemoryMarshal.GetArrayDataReference(power.BB);
                Vector128<double> acc = Vector128<double>.Zero;
                for (int n = 0; n < len; n += Vector128<double>.Count)
                {
                    Vector128<double> u = Vector128.FusedMultiplyAdd(Vector128.LoadUnsafe(ref bb, (nuint)n), vtj, Vector128.LoadUnsafe(ref aa, (nuint)n));
                    (Vector128<double> su, Vector128<double> cu) = Vector128.SinCos(u);
                    acc += Vector128.FusedMultiplyAdd(Vector128.LoadUnsafe(ref ss, (nuint)n), su, Vector128.LoadUnsafe(ref cc, (nuint)n) * cu);
                }
                result = Math.FusedMultiplyAdd(tPow, Vector128.Sum(acc), result);
            }
            return result;
        }
    }
}
