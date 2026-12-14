// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace VSOP2013
{
    public enum TimeFrame
    {
        UTC = 0,
        TAI = 1,
        TT = 2,
        TDB = 3
    }

    public sealed class VSOPTime
    {
        // TAI = UTC + 37 s, TT = TAI + 32.184 s, TDB ≈ TT (difference < 2 ms).
        private const long TaiMinusUtcTicks = 37L * TimeSpan.TicksPerSecond;
        private const long TtMinusUtcTicks = TaiMinusUtcTicks + 321_840_000L; // 32.184 s

        internal static readonly long J2000Ticks = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;

        private readonly DateTime _utc;

        /// <summary>Coordinated Universal Time.</summary>
        public DateTime UTC => _utc;

        /// <summary>International Atomic Time.</summary>
        public DateTime TAI => _utc.AddTicks(TaiMinusUtcTicks);

        /// <summary>Terrestrial Time (TT / TDT).</summary>
        public DateTime TT => _utc.AddTicks(TtMinusUtcTicks);

        /// <summary>Barycentric Dynamical Time.</summary>
        public DateTime TDB => _utc.AddTicks(TtMinusUtcTicks);

        /// <summary>Julian Date in TDB.</summary>
        public double JulianDate => ToJulianDate(TDB);

        /// <summary>Days since J2000.0 (JD 2451545.0) in TDB.</summary>
        public double J2000 => ToJ2000(TDB);

        public VSOPTime(DateTime dt, TimeFrame sourceFrame)
        {
            DateTime normalized = dt.Kind == DateTimeKind.Local
                ? dt.ToUniversalTime()
                : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
            _utc = ChangeFrame(normalized, sourceFrame, TimeFrame.UTC);
        }

        /// <summary>
        /// Converts a <see cref="DateTime"/> between time frames.
        /// </summary>
        public static DateTime ChangeFrame(DateTime dt, TimeFrame sourceFrame, TimeFrame targetFrame)
        {
            long delta = OffsetTicksFromUtc(targetFrame) - OffsetTicksFromUtc(sourceFrame);
            return delta == 0L ? dt : dt.AddTicks(delta);
        }

        private static long OffsetTicksFromUtc(TimeFrame frame) => frame switch
        {
            TimeFrame.UTC => 0L,
            TimeFrame.TAI => TaiMinusUtcTicks,
            TimeFrame.TT or TimeFrame.TDB => TtMinusUtcTicks,
            _ => throw new ArgumentOutOfRangeException(nameof(frame), frame, null),
        };

        /// <summary>
        /// Converts a TDB <see cref="DateTime"/> to days since J2000.0.
        /// </summary>
        public static double ToJ2000(DateTime dt)
        {
            // OADate is discontinuous before 1899-12-30, so use ticks instead.
            return (double)(dt.Ticks - J2000Ticks) / TimeSpan.TicksPerDay;
        }

        /// <summary>
        /// Converts a TDB <see cref="DateTime"/> to Julian Date.
        /// </summary>
        public static double ToJulianDate(DateTime dt) => ToJ2000(dt) + 2451545.0d;

        /// <summary>
        /// Converts days since J2000.0 (TDB) to a UTC-kind <see cref="DateTime"/> in the TDB frame.
        /// </summary>
        public static DateTime FromJ2000(double j2000)
        {
            return new DateTime(J2000Ticks + (long)Math.Round(j2000 * TimeSpan.TicksPerDay), DateTimeKind.Utc);
        }

        /// <summary>
        /// Converts a Julian Date (TDB) to a UTC-kind <see cref="DateTime"/> in the TDB frame.
        /// </summary>
        public static DateTime FromJulianDate(double julianDate) => FromJ2000(julianDate - 2451545.0d);
    }
}
