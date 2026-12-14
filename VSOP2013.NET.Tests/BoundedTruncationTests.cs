// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace VSOP2013.Tests;

/// <summary>
/// Validates bounded precision modes, custom horizons, secular polynomial precision,
/// time conversions, and thread safety of <see cref="Calculator"/>.
/// </summary>
[TestClass]
public class BoundedTruncationTests
{
    private static readonly DateTime _j2000 = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly VSOPBody[] _bodies = Enum.GetValues<VSOPBody>().Where(b => b != VSOPBody.SUN).ToArray();
    private static readonly VSOPVariable[] _variables = Enum.GetValues<VSOPVariable>();

    private static Calculator _full = null!;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        _full = new Calculator(SimdMode.Auto, PrecisionMode.Full);
    }

    [TestMethod]
    public void InvalidArgumentsThrow()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Calculator(SimdMode.Scalar, PrecisionMode.Custom));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Calculator(SimdMode.Scalar, (PrecisionMode)42));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(-0.1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(1d, maxMillennia: 0d));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(1d, maxMillennia: -1d));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(1d, maxMillennia: double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Calculator.CreateBounded(1d, maxMillennia: double.PositiveInfinity));

        VSOPTime now = new(_j2000, TimeFrame.TDB);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _full.GetPlanetPosition(VSOPBody.SUN, now));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _full.GetPlanetPosition((VSOPBody)42, now));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _full.GetVariable(VSOPBody.SUN, VSOPVariable.A, now));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _full.GetVariable(VSOPBody.EMB, (VSOPVariable)99, now));
    }

    [TestMethod]
    public void MetadataMatchesConfiguration()
    {
        Assert.AreEqual(PrecisionMode.Full, _full.Precision);
        Assert.AreEqual(0d, _full.ToleranceArcsec);
        Assert.AreEqual(double.PositiveInfinity, _full.MaxMillennia);

        Calculator fast = new(SimdMode.Scalar, PrecisionMode.Fast);
        Assert.AreEqual(PrecisionMode.Fast, fast.Precision);
        Assert.AreEqual(1d, fast.ToleranceArcsec);
        Assert.AreEqual(1d, fast.MaxMillennia);

        Calculator customBounded = Calculator.CreateBounded(0.1d, SimdMode.Scalar, maxMillennia: 2d);
        Assert.AreEqual(PrecisionMode.Custom, customBounded.Precision);
        Assert.AreEqual(0.1d, customBounded.ToleranceArcsec);
        Assert.AreEqual(2d, customBounded.MaxMillennia);

        Calculator zeroBounded = Calculator.CreateBounded(0d, SimdMode.Scalar);
        Assert.AreEqual(PrecisionMode.Full, zeroBounded.Precision);
        Assert.AreEqual(0d, zeroBounded.ToleranceArcsec);
        Assert.AreEqual(double.PositiveInfinity, zeroBounded.MaxMillennia);
    }

    [TestMethod]
    public void VSOPTimeConversionsAreConsistent()
    {
        // Unspecified kind is treated as UTC rather than silently shifted by local timezone.
        DateTime unspecifiedJ2000 = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Unspecified);
        VSOPTime t1 = new(unspecifiedJ2000, TimeFrame.TDB);
        VSOPTime t2 = new(_j2000, TimeFrame.TDB);

        Assert.AreEqual(t2.UTC, t1.UTC);
        Assert.AreEqual(DateTimeKind.Utc, t1.UTC.Kind);
        Assert.AreEqual(0d, t1.J2000, 1e-12);
        Assert.AreEqual(2451545.0d, t1.JulianDate, 1e-12);
        Assert.AreEqual(_j2000, VSOPTime.FromJulianDate(2451545.0d));
        Assert.AreEqual(TimeSpan.FromSeconds(37), t1.TAI - t1.UTC);
        Assert.AreEqual(TimeSpan.FromSeconds(69.184), t1.TDB - t1.UTC);
        Assert.AreEqual(t1.TT, t1.TDB);
    }

    [TestMethod]
    public void TruncatedModesKeepStrictlyFewerPeriodicTermsAndAllSecularTerms()
    {
        Calculator high = new(SimdMode.Scalar, PrecisionMode.High);
        Calculator fast = new(SimdMode.Scalar, PrecisionMode.Fast);
        Calculator ultraFast = new(SimdMode.Scalar, PrecisionMode.UltraFast);

        Assert.AreEqual(492, _full.SecularTermCount);
        Assert.AreEqual(492, high.SecularTermCount);
        Assert.AreEqual(492, fast.SecularTermCount);
        Assert.AreEqual(492, ultraFast.SecularTermCount);

        Assert.AreEqual(2_607_455, _full.PeriodicTermCount);
        Assert.IsTrue(
            high.PeriodicTermCount < _full.PeriodicTermCount &&
            fast.PeriodicTermCount < high.PeriodicTermCount &&
            ultraFast.PeriodicTermCount < fast.PeriodicTermCount &&
            ultraFast.PeriodicTermCount > 0,
            $"Full {_full.PeriodicTermCount}, High {high.PeriodicTermCount}, Fast {fast.PeriodicTermCount}, UltraFast {ultraFast.PeriodicTermCount}");
    }

    /// <summary>
    /// Strict truncation bound: over +-1000 years every elliptic variable stays within its budget of the full series.
    /// </summary>
    [TestMethod]
    [DataRow(PrecisionMode.High)]
    [DataRow(PrecisionMode.Fast)]
    [DataRow(PrecisionMode.UltraFast)]
    public void BoundedTruncationErrorIsWithinBudget(PrecisionMode precision)
    {
        const int Samples = 101;
        Calculator truncated = new(SimdMode.Auto, precision);
        double tolerance = VSOPData.ToleranceArcsec(precision);
        AssertWithinBudget(truncated, tolerance, minMillennia: -1d, maxMillennia: 1d, Samples, precision.ToString());
    }

    /// <summary>
    /// Extended horizon bound: weighting by maxMillennia^alpha protects high powers of time (up to T^20)
    /// across years 0010..4000 (|T| up to 2 millennia), including Saturn and Pluto.
    /// </summary>
    [TestMethod]
    public void CustomHorizonBoundsHighPowerTerms()
    {
        const double ToleranceArcsec = 1d;
        const double MaxMillennia = 2d;
        const int Samples = 101;
        Calculator truncated = Calculator.CreateBounded(ToleranceArcsec, SimdMode.Auto, MaxMillennia);
        // .NET DateTime starts at year 0001, so test [-1.99, +2.0] millennia (years 0010..4000).
        AssertWithinBudget(truncated, ToleranceArcsec, minMillennia: -1.99d, maxMillennia: MaxMillennia, Samples, $"Bounded({ToleranceArcsec}\", 0010..4000)");
    }

    /// <summary>
    /// The secular polynomial of every planet's mean longitude (with mean motion reduced modulo 2pi)
    /// must match an independent 28-digit decimal evaluation far from J2000.
    /// </summary>
    [TestMethod]
    public void SecularPolynomialIsEvaluatedToFullPrecision()
    {
        const decimal TicksPerMillennium = 315576000000000000m;
        const decimal Tau = 6.2831853071795864769252867666m;
        long j2000Ticks = VSOPTime.J2000Ticks;

        VSOPTime[] times =
        [
            new(new DateTime(1001, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1234567), TimeFrame.TDB),
            new(new DateTime(1987, 6, 5, 4, 3, 2, DateTimeKind.Utc), TimeFrame.TDB),
            new(new DateTime(2999, 12, 31, 23, 59, 59, DateTimeKind.Utc).AddTicks(9999999), TimeFrame.TDB),
        ];

        int checkedCount = 0;
        StringBuilder failures = new();
        foreach (PlanetTable planet in VSOPData.Load())
        {
            PowerTable[] powers = planet.variables[VSOPVariable.L].PowerTables;
            decimal[] secular = new decimal[powers.Length];
            double[] hi = new double[powers.Length];
            double[] lo = new double[powers.Length];
            for (int it = 0; it < powers.Length; it++)
            {
                Term[] terms = powers[it]?.Terms ?? [];
                VSOPData.SplitSecular(terms, it, hi, lo, out _);
                foreach (Term term in terms)
                {
                    if (term.bb == 0d)
                    {
                        // All secular terms in VSOP2013 have aa == 0, ss == 0, so contribution is exact cc.
                        Assert.AreEqual(0d, term.aa);
                        Assert.AreEqual(0d, term.ss);
                        secular[it] += Exact(term.cc);
                    }
                }
            }

            foreach (VSOPTime time in times)
            {
                decimal t = (time.TDB.Ticks - j2000Ticks) / TicksPerMillennium;
                decimal value = 0m;
                decimal tPow = 1m;
                for (int it = 0; it < secular.Length; it++)
                {
                    value += secular[it] * tPow;
                    tPow *= t;
                }
                value -= decimal.Floor(value / Tau) * Tau;

                double td = VSOPData.Millennia(time, out double tError);
                double actualValue = VSOPData.NormalizeAngle(VSOPData.Secular(hi, lo, td, tError, reduce: true));

                double diff = AngleDiff((double)value, actualValue);
                if (diff > 4e-15)
                {
                    failures.AppendLine($"{planet.Body} {time.TDB:o}: longitude diff {diff:E3}");
                }
                checkedCount++;
            }
        }

        Assert.AreEqual(_bodies.Length * times.Length, checkedCount);
        Assert.AreEqual(0, failures.Length, failures.ToString());

        static decimal Exact(double x) => decimal.Parse(
            x.ToString("E27", CultureInfo.InvariantCulture),
            NumberStyles.Float,
            CultureInfo.InvariantCulture);
    }

    [TestMethod]
    public async Task AsyncAndConcurrentCallsMatchSync()
    {
        Calculator fast = new(SimdMode.Auto, PrecisionMode.Fast);
        VSOPTime time = new(new DateTime(2025, 6, 15, 12, 0, 0, DateTimeKind.Utc), TimeFrame.UTC);

        VSOPResult_ELL syncPos = fast.GetPlanetPosition(VSOPBody.EMB, time);
        VSOPResult_ELL asyncPos = await fast.GetPlanetPositionAsync(VSOPBody.EMB, time);
        CollectionAssert.AreEqual(syncPos.Variables.ToArray(), asyncPos.Variables.ToArray());

        double syncVar = fast.GetVariable(VSOPBody.PLUTO, VSOPVariable.L, time);
        double asyncVar = await fast.GetVariableAsync(VSOPBody.PLUTO, VSOPVariable.L, time);
        Assert.AreEqual(syncVar, asyncVar);

        double[][] expected = _bodies.Select(b => fast.GetPlanetPosition(b, time).Variables.ToArray()).ToArray();
        double[][] actual = new double[_bodies.Length][];
        Parallel.For(0, _bodies.Length, i =>
        {
            actual[i] = fast.GetPlanetPosition(_bodies[i], time).Variables.ToArray();
        });
        for (int i = 0; i < _bodies.Length; i++)
        {
            CollectionAssert.AreEqual(expected[i], actual[i], _bodies[i].ToString());
        }
    }

    private void AssertWithinBudget(Calculator truncated, double toleranceArcsec, double minMillennia, double maxMillennia, int samples, string label)
    {
        double startDays = VSOPData.A1000 * minMillennia;
        double endDays = VSOPData.A1000 * maxMillennia;
        double worstRatio = 0d;
        string worstCase = string.Empty;
        StringBuilder failures = new();

        for (int s = 0; s < samples; s++)
        {
            double offsetDays = startDays + (endDays - startDays) * s / (samples - 1);
            VSOPTime time = new(_j2000.AddDays(offsetDays), TimeFrame.TDB);

            foreach (VSOPBody body in _bodies)
            {
                ReadOnlySpan<double> expected = _full.GetPlanetPosition(body, time).Variables;
                ReadOnlySpan<double> actual = truncated.GetPlanetPosition(body, time).Variables;

                for (int i = 0; i < _variables.Length; i++)
                {
                    VSOPVariable variable = _variables[i];
                    double budget = VSOPData.Budget(body, variable, toleranceArcsec);
                    double diff = variable == VSOPVariable.L
                        ? AngleDiff(expected[i], actual[i])
                        : Math.Abs(actual[i] - expected[i]);

                    double ratio = diff / budget;
                    if (ratio > worstRatio)
                    {
                        worstRatio = ratio;
                        worstCase = $"{body} {variable} at {time.TDB:yyyy-MM-dd}";
                    }

                    // Small slack for floating-point rounding between the two evaluations.
                    if (diff > budget * (1d + 1e-9) + 1e-14)
                    {
                        failures.AppendLine($"{body} {variable} {time.TDB:yyyy-MM-dd}: diff {diff:E3}, budget {budget:E3} (ratio {ratio:F3})");
                    }
                }
            }
        }

        TestContext.WriteLine($"{label}: kept {truncated.PeriodicTermCount:N0} periodic terms, worst error / budget = {worstRatio:F3} ({worstCase})");
        Assert.AreEqual(0, failures.Length, failures.ToString());
    }

    private static double AngleDiff(double expected, double actual)
    {
        double diff = Math.Abs(actual - expected) % Math.Tau;
        return Math.Min(diff, Math.Tau - diff);
    }
}
