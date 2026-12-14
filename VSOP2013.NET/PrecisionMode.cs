// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace VSOP2013
{
    /// <summary>
    /// Selects how much of the VSOP2013 series <see cref="Calculator"/> evaluates.
    /// </summary>
    /// <remarks>
    /// Bounded modes keep all secular (polynomial, zero-frequency) terms and drop the periodic terms
    /// with the smallest worst-case contribution across all powers of time while the sum of dropped
    /// contributions stays within each variable's budget. For preset modes this guarantees the truncation
    /// error over |t - J2000| &lt;= 1000 years: the tolerance in radians for L, K, H, Q, P, and the
    /// tolerance times the planet's semi-major axis a0 (in au) for A.
    /// </remarks>
    public enum PrecisionMode
    {
        /// <summary>Full series; reproduces the official VSOP2013.ctl values.</summary>
        Full = 0,

        /// <summary>Bounded truncation error at most 0.01 arcseconds (10 mas) over |t - J2000| &lt;= 1000 years.</summary>
        High = 1,

        /// <summary>Bounded truncation error at most 1 arcsecond over |t - J2000| &lt;= 1000 years.</summary>
        Fast = 2,

        /// <summary>Bounded truncation error at most 10 arcseconds over |t - J2000| &lt;= 1000 years, for visualization.</summary>
        UltraFast = 3,

        /// <summary>Custom bounded tolerance and validity horizon created via <see cref="Calculator.CreateBounded"/>.</summary>
        Custom = 4,
    }
}
