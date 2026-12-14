// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace VSOP2013.Tests.Reports;

/// <summary>
/// Diagnostic precision reports (no assertions). Each report samples +-1000 years around J2000
/// and compares a calculator configuration against the full-series double scalar reference.
/// Output files are written next to the test assembly.
/// </summary>
[TestClass]
[TestCategory("Report")]
public class PrecisionReports
{
    private const int Samples = 2001;
    private const double SpanDays = 365250d;
    private const double NearDays = 36525d;
    private const double RadToArcsec = 180d * 3600d / Math.PI;

    private static Calculator _reference = null!;
    private static VSOPTime[] _times = null!;
    private static (VSOPBody Body, VSOPVariable Variable)[] _groups = null!;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        _reference = new Calculator(SimdMode.Scalar);

        DateTime j2000 = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        _times = new VSOPTime[Samples];
        for (int i = 0; i < Samples; i++)
        {
            _times[i] = new VSOPTime(j2000.AddDays(-SpanDays + 2 * SpanDays * i / (Samples - 1)), TimeFrame.TDB);
        }

        _groups = Enum.GetValues<VSOPBody>().Where(b => b != VSOPBody.SUN)
            .SelectMany(b => Enum.GetValues<VSOPVariable>().Select(v => (b, v)))
            .ToArray();
    }

    [TestMethod]
    public void DoubleSimdVsDoubleScalar()
    {
        Calculator simd = new(SimdMode.Auto);
        WriteReport($"Calculator ({simd.Mode}) vs Calculator (Scalar), full series.",
            simd.GetVariable, "Report_DoubleSimd.txt");
    }

    [TestMethod]
    [DataRow(PrecisionMode.High)]
    [DataRow(PrecisionMode.Fast)]
    [DataRow(PrecisionMode.UltraFast)]
    public void BoundedPrecisionVsDoubleFull(PrecisionMode precision)
    {
        Calculator calculator = new(SimdMode.Auto, precision);
        WriteReport($"Calculator ({calculator.Mode}, {precision}, {VSOPData.ToleranceArcsec(precision)}\") vs Calculator (Scalar), full series.",
            calculator.GetVariable, $"Report_{precision}.txt");
    }

    [TestMethod]
    public void TermCountsByPrecisionMode()
    {
        List<PlanetTable> planets = VSOPData.Load();
        PrecisionMode[] modes = [PrecisionMode.Full, PrecisionMode.High, PrecisionMode.Fast, PrecisionMode.UltraFast];

        StringBuilder report = new();
        report.AppendLine("Secular terms (bb = 0, always evaluated) and periodic terms kept per bounded PrecisionMode (+-1000 y).");
        report.AppendLine($"Body     Var | {"Secular",8} | {string.Join(" ", modes.Select(m => $"{m,10}"))}");

        long[] totals = new long[modes.Length + 1];
        foreach (PlanetTable planet in planets.OrderBy(p => p.Body))
        {
            long[] bodyTotals = new long[modes.Length + 1];
            foreach (VariableTable variable in planet.variables.Values.OrderBy(v => v.Variable))
            {
                double[] hi = new double[variable.PowerTables.Length];
                double[] lo = new double[variable.PowerTables.Length];
                int secularCount = 0;
                Term[][] periodic = new Term[variable.PowerTables.Length][];
                for (int it = 0; it < variable.PowerTables.Length; it++)
                {
                    periodic[it] = VSOPData.SplitSecular(variable.PowerTables[it]?.Terms ?? [], it, hi, lo, out int sec);
                    secularCount += sec;
                }

                long[] counts = new long[modes.Length + 1];
                counts[0] = secularCount;
                for (int m = 0; m < modes.Length; m++)
                {
                    double budget = VSOPData.Budget(planet.Body, variable.Variable, VSOPData.ToleranceArcsec(modes[m]));
                    counts[m + 1] = VSOPData.TruncateBounded(periodic, budget).Sum(p => (long)p.Length);
                }

                for (int i = 0; i < counts.Length; i++)
                {
                    bodyTotals[i] += counts[i];
                    totals[i] += counts[i];
                }
                report.AppendLine($"{planet.Body,-8} {variable.Variable,-3} | {counts[0],8} | {string.Join(" ", counts.Skip(1).Select(c => $"{c,10}"))}");
            }
            report.AppendLine($"{planet.Body,-8} SUM | {bodyTotals[0],8} | {string.Join(" ", bodyTotals.Skip(1).Select(c => $"{c,10}"))}");
        }
        report.AppendLine($"TOTAL        | {totals[0],8} | {string.Join(" ", totals.Skip(1).Select(c => $"{c,10}"))}");

        Write(report, "Report_TermCounts.txt");
    }

    private void WriteReport(string title, Func<VSOPBody, VSOPVariable, VSOPTime, double> evaluate, string fileName)
    {
        string[] lines = new string[_groups.Length];

        // Each (body, variable) group is independent and calculators are read-only after construction.
        Parallel.For(0, _groups.Length, g =>
        {
            (VSOPBody body, VSOPVariable variable) = _groups[g];
            double[] diffs = new double[Samples];
            double nearMax = 0d;
            for (int i = 0; i < Samples; i++)
            {
                double expected = _reference.GetVariable(body, variable, _times[i]);
                double actual = evaluate(body, variable, _times[i]);
                double diff = Math.Abs(actual - expected);
                // L is normalized to [0, 2pi), so a value near the wrap point may land on the other side.
                if (variable == VSOPVariable.L)
                {
                    diff = Math.Min(diff, Math.Tau - diff);
                }
                diffs[i] = diff;
                if (Math.Abs(_times[i].J2000) <= NearDays)
                {
                    nearMax = Math.Max(nearMax, diff);
                }
            }
            double mean = diffs.Average();
            double rms = Math.Sqrt(diffs.Average(d => d * d));
            Array.Sort(diffs);
            double max = diffs[^1];
            string arcsec = variable == VSOPVariable.L
                ? string.Create(CultureInfo.InvariantCulture, $"{max * RadToArcsec,-10:E2} {nearMax * RadToArcsec,-10:E2}")
                : string.Empty;
            lines[g] = string.Create(CultureInfo.InvariantCulture,
                $"{body,-8} {variable,-3} | {max,-10:E2} {mean,-10:E2} {rms,-10:E2} {diffs[Samples / 2],-10:E2} {diffs[(int)(Samples * 0.99)],-10:E2} | {nearMax,-10:E2} | {arcsec}");
        });

        StringBuilder report = new();
        report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{title} +-1000 y around J2000 ({Samples} samples)."));
        report.AppendLine("A in au, L in rad, K/H/Q/P unitless. Near = |t-J2000| <= 100 y.");
        report.AppendLine("Body     Var | Max abs    Mean abs   RMS        P50        P99        | Near max   | L max\"     L near max\"");
        foreach (string line in lines)
        {
            report.AppendLine(line.TrimEnd());
        }
        Write(report, fileName);
    }

    private void Write(StringBuilder report, string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, fileName);
        File.WriteAllText(path, report.ToString());
        TestContext.WriteLine(report.ToString());
        TestContext.WriteLine($"Report written to {path}");
    }
}
