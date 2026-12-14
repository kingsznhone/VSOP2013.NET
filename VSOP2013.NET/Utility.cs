// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace VSOP2013
{
    public static class Utility
    {
        /// <summary>
        /// Standard gravitational parameters GM (au^3 / day^2) from VSOP2013.f.
        /// </summary>
        public static readonly IReadOnlyDictionary<VSOPBody, double> GM = new Dictionary<VSOPBody, double>
        {
            [VSOPBody.SUN]     = 2.9591220836841438269e-04d,
            [VSOPBody.MERCURY] = 4.9125474514508118699e-11d,
            [VSOPBody.VENUS]   = 7.2434524861627027000e-10d,
            [VSOPBody.EMB]     = 8.9970116036316091182e-10d,
            [VSOPBody.MARS]    = 9.5495351057792580598e-11d,
            [VSOPBody.JUPITER] = 2.8253458420837780000e-07d,
            [VSOPBody.SATURN]  = 8.4597151856806587398e-08d,
            [VSOPBody.URANUS]  = 1.2920249167819693900e-08d,
            [VSOPBody.NEPTUNE] = 1.5243589007842762800e-08d,
            [VSOPBody.PLUTO]   = 2.1886997654259696800e-12d,
        }.ToFrozenDictionary();

        // VSOP2013 frame rotation from Dynamical J2000 ecliptic to ICRS J2000 equatorial:
        //   R = Rz(phi) * Rx(eps)
        // where eps = 23° 26' 21.411360" is the J2000 mean obliquity of the ecliptic
        // and   phi = -0.051880"         is the equinox frame bias in longitude.
        private static readonly double _obliquityJ2000 = (23.0d + 26.0d / 60.0d + 21.411360d / 3600.0d) * (Math.PI / 180.0d);
        private static readonly double _equinoxBiasJ2000 = -0.051880d * (Math.PI / 648000.0d);
        private static readonly Matrix3x3 _dynamicalToIcrs = Matrix3x3.RotationZ(_equinoxBiasJ2000) * Matrix3x3.RotationX(_obliquityJ2000);

        /// <summary>
        /// Converts Cartesian coordinates to spherical coordinates.
        /// </summary>
        /// <param name="xyz">x, y, z (au), dx, dy, dz (au/day).</param>
        /// <returns>l (rad), b (rad), r (au), dl (rad/day), db (rad/day), dr (au/day).</returns>
        public static double[] XYZtoLBR(double[] xyz)
        {
            Vec3 pos = new(xyz[0], xyz[1], xyz[2]);
            Vec3 vel = new(xyz[3], xyz[4], xyz[5]);

            double rho2 = pos.X * pos.X + pos.Y * pos.Y;
            double rho = Math.Sqrt(rho2);
            double r2 = pos.LengthSquared;
            double r = Math.Sqrt(r2);

            double l = VSOPData.NormalizeAngle(Math.Atan2(pos.Y, pos.X));
            double b = Math.Asin(pos.Z / r);

            // Inverse Jacobian J^-1 = d(r, b, l) / d(x, y, z)
            //   dr/d(x,y,z) = ( x/r,           y/r,          z/r  )
            //   db/d(x,y,z) = (-x*z/(r^2*rho), -y*z/(r^2*rho), rho/r^2)
            //   dl/d(x,y,z) = (-y/rho^2,        x/rho^2,      0   )
            Matrix3x3 invJacobian = new(
                 pos.X / r,                   pos.Y / r,                  pos.Z / r,
                -pos.X * pos.Z / (r2 * rho), -pos.Y * pos.Z / (r2 * rho), rho / r2,
                -pos.Y / rho2,                pos.X / rho2,               0.0d);

            Vec3 rates = invJacobian * vel; // (dr, db, dl)
            return [l, b, r, rates.Z, rates.Y, rates.X];
        }

        /// <summary>
        /// Converts spherical coordinates to Cartesian coordinates.
        /// </summary>
        /// <param name="lbr">l (rad), b (rad), r (au), dl (rad/day), db (rad/day), dr (au/day).</param>
        /// <returns>x, y, z (au), dx, dy, dz (au/day).</returns>
        public static double[] LBRtoXYZ(double[] lbr)
        {
            double l = lbr[0];
            double b = lbr[1];
            double r = lbr[2];
            double dl = lbr[3];
            double db = lbr[4];
            double dr = lbr[5];

            (double sinL, double cosL) = Math.SinCos(l);
            (double sinB, double cosB) = Math.SinCos(b);

            Vec3 pos = new(
                r * cosB * cosL,
                r * cosB * sinL,
                r * sinB);

            // Jacobian J = d(x, y, z) / d(r, b, l)
            Matrix3x3 jacobian = new(
                cosB * cosL, -r * sinB * cosL, -r * cosB * sinL,
                cosB * sinL, -r * sinB * sinL,  r * cosB * cosL,
                sinB,         r * cosB,         0.0d);

            Vec3 vel = jacobian * new Vec3(dr, db, dl);
            return [pos.X, pos.Y, pos.Z, vel.X, vel.Y, vel.Z];
        }

        /// <summary>
        /// Converts equinoctial elliptic elements to Cartesian heliocentric state (translated from VSOP2013.f).
        /// </summary>
        /// <param name="body">Planet.</param>
        /// <param name="ell">Elliptic elements: a, l, k, h, q, p.</param>
        /// <returns>Cartesian heliocentric coordinates: x, y, z (au), dx, dy, dz (au/day).</returns>
        /// <remarks>Defined for elliptic elements with a &gt; 0, k² + h² &lt; 1, and q² + p² &lt;= 1.</remarks>
        public static double[] ELLtoXYZ(VSOPBody body, double[] ell)
        {
            double a = ell[0];
            double l = ell[1];
            double k = ell[2]; // e * cos(varpi)
            double h = ell[3]; // e * sin(varpi)
            double q = ell[4]; // sin(i/2) * cos(Omega)
            double p = ell[5]; // sin(i/2) * sin(Omega)

            double mu = GM[body] + GM[VSOPBody.SUN];
            double phi = Math.Sqrt(1.0d - k * k - h * h); // sqrt(1 - e^2)
            double chi = Math.Sqrt(1.0d - q * q - p * p); // cos(i/2)
            double beta = 1.0d / (1.0d + phi);

            // Solve the equinoctial Kepler equation: lambda = E - k*sin(E) + h*cos(E)
            // Initial series expansion guess for eccentric longitude E from mean anomaly M = lambda - varpi.
            double ecc = double.Hypot(k, h);
            double ecc2 = ecc * ecc;
            double ecc3 = ecc2 * ecc;
            double meanLong = VSOPData.NormalizeAngle(l);
            double meanAnom = meanLong - Math.Atan2(h, k);
            double eccLong = meanLong
                + (ecc - 0.125d * ecc3) * Math.Sin(meanAnom)
                + 0.5d * ecc2 * Math.Sin(2.0d * meanAnom)
                + 0.375d * ecc3 * Math.Sin(3.0d * meanAnom);

            bool converged = false;
            for (int iteration = 0; iteration < 50; iteration++)
            {
                (double sinE, double cosE) = Math.SinCos(eccLong);
                // Residual: f(E) = lambda - E + k*sin(E) - h*cos(E);  -f'(E) = 1 - k*cos(E) - h*sin(E) = r/a
                double residual = meanLong - eccLong + (k * sinE - h * cosE);
                double rOverA = 1.0d - (k * cosE + h * sinE);
                double next = eccLong + residual / rOverA;
                if (Math.Abs(next - eccLong) <= 1e-15 || next == eccLong)
                {
                    eccLong = next;
                    converged = true;
                    break;
                }
                eccLong = next;
            }
            if (!converged)
            {
                throw new InvalidOperationException("Kepler equation did not converge.");
            }

            // Unit position (cos F, sin F) in the equinoctial orbital plane
            (double sE, double cE) = Math.SinCos(eccLong);
            double rOverAFinal = 1.0d - (k * cE + h * sE);
            double kSinEminusHCosE = k * sE - h * cE;
            double cosF = (-k + cE + beta * h * kSinEminusHCosE) / rOverAFinal;
            double sinF = (-h + sE - beta * k * kSinEminusHCosE) / rOverAFinal;

            // Equinoctial orbital plane basis vectors e1, e2
            Vec3 e1 = new(1.0d - 2.0d * p * p, 2.0d * p * q,       -2.0d * p * chi);
            Vec3 e2 = new(2.0d * p * q,        1.0d - 2.0d * q * q, 2.0d * q * chi);

            double r = a * rOverAFinal;
            Vec3 pos = r * (cosF * e1 + sinF * e2);

            // Velocity from orbital-plane components: v = n * a / sqrt(1 - e^2) * (-(h + sin F)*e1 + (k + cos F)*e2)
            double meanMotion = Math.Sqrt(mu) / (a * Math.Sqrt(a));
            double vScale = meanMotion * a / phi;
            Vec3 vel = vScale * (-(h + sinF) * e1 + (k + cosF) * e2);

            return [pos.X, pos.Y, pos.Z, vel.X, vel.Y, vel.Z];
        }

        /// <summary>
        /// Converts elliptic elements to spherical heliocentric coordinates.
        /// </summary>
        public static double[] ELLtoLBR(VSOPBody body, double[] ell) => XYZtoLBR(ELLtoXYZ(body, ell));

        /// <summary>
        /// Converts Cartesian heliocentric state to equinoctial elliptic elements (inverse of <see cref="ELLtoXYZ"/>).
        /// </summary>
        /// <param name="body">Planet.</param>
        /// <param name="xyz">Cartesian heliocentric coordinates: x, y, z (au), dx, dy, dz (au/day).</param>
        /// <returns>Elliptic elements: a, l, k, h, q, p.</returns>
        /// <remarks>Defined for non-degenerate elliptic states excluding zero angular momentum and 180-degree inclination.</remarks>
        public static double[] XYZtoELL(VSOPBody body, double[] xyz)
        {
            Vec3 rVec = new(xyz[0], xyz[1], xyz[2]);
            Vec3 vVec = new(xyz[3], xyz[4], xyz[5]);

            double mu = GM[body] + GM[VSOPBody.SUN];
            double r = rVec.Length;
            double v2 = vVec.LengthSquared;

            // Semi-major axis from vis-viva equation: v^2 = mu * (2/r - 1/a)
            double a = mu * r / (2.0d * mu - r * v2);

            // Specific angular momentum vector: h = r x v
            Vec3 angMom = Vec3.Cross(rVec, vVec);
            double hMag = angMom.Length;

            // Inclination elements: q = sin(i/2)*cos(Omega), p = sin(i/2)*sin(Omega)
            // Derived from 2*|h|*cos(i/2) = sqrt(2*|h|*(|h| + h_z))
            double qpDenom = Math.Sqrt(2.0d * hMag * (hMag + angMom.Z));
            double q = -angMom.Y / qpDenom;
            double p =  angMom.X / qpDenom;
            double chi = Math.Sqrt(1.0d - q * q - p * p);

            // Equinoctial orbital plane basis vectors e1, e2
            Vec3 e1 = new(1.0d - 2.0d * p * p, 2.0d * p * q,       -2.0d * p * chi);
            Vec3 e2 = new(2.0d * p * q,        1.0d - 2.0d * q * q, 2.0d * q * chi);

            // Laplace-Runge-Lenz eccentricity vector: e = ((v^2 - mu/r)*r - (r.v)*v) / mu
            Vec3 eccVec = ((v2 - mu / r) * rVec - Vec3.Dot(rVec, vVec) * vVec) / mu;

            // Eccentricity elements by projection onto the orbital plane: k = e.e1, h = e.e2
            double k = Vec3.Dot(eccVec, e1);
            double h = Vec3.Dot(eccVec, e2);
            double ecc = double.Hypot(k, h);
            double phi = Math.Sqrt(1.0d - k * k - h * h);

            // True longitude F -> eccentric longitude E -> mean longitude L
            double cosF = Vec3.Dot(rVec, e1) / r;
            double sinF = Vec3.Dot(rVec, e2) / r;
            double trueLong = Math.Atan2(sinF, cosF);

            double varpi = Math.Atan2(h, k);
            (double sinNu, double cosNu) = Math.SinCos(trueLong - varpi);
            double denomE = 1.0d + ecc * cosNu;
            double eccAnom = Math.Atan2(phi * sinNu / denomE, (ecc + cosNu) / denomE);
            double eccLong = eccAnom + varpi;

            // Equinoctial Kepler equation: L = E - k*sin(E) + h*cos(E)
            (double sinE, double cosE) = Math.SinCos(eccLong);
            double meanLong = VSOPData.NormalizeAngle(eccLong - k * sinE + h * cosE);

            return [a, meanLong, k, h, q, p];
        }

        /// <summary>
        /// Converts spherical heliocentric coordinates to elliptic elements.
        /// </summary>
        public static double[] LBRtoELL(VSOPBody body, double[] lbr) => XYZtoELL(body, LBRtoXYZ(lbr));

        /// <summary>
        /// Rotates Cartesian state from Dynamical J2000 ecliptic frame to ICRS J2000 equatorial frame.
        /// </summary>
        public static double[] DynamicaltoICRS(double[] dynamical)
        {
            Vec3 pos = _dynamicalToIcrs * new Vec3(dynamical[0], dynamical[1], dynamical[2]);
            Vec3 vel = _dynamicalToIcrs * new Vec3(dynamical[3], dynamical[4], dynamical[5]);
            return [pos.X, pos.Y, pos.Z, vel.X, vel.Y, vel.Z];
        }

        /// <summary>
        /// Rotates Cartesian state from ICRS J2000 equatorial frame to Dynamical J2000 ecliptic frame.
        /// </summary>
        public static double[] ICRStoDynamical(double[] icrs)
        {
            // Orthogonal rotation matrix: R^-1 = R^T.
            Vec3 pos = _dynamicalToIcrs.MultiplyTranspose(new Vec3(icrs[0], icrs[1], icrs[2]));
            Vec3 vel = _dynamicalToIcrs.MultiplyTranspose(new Vec3(icrs[3], icrs[4], icrs[5]));
            return [pos.X, pos.Y, pos.Z, vel.X, vel.Y, vel.Z];
        }

        private readonly record struct Vec3(double X, double Y, double Z)
        {
            public double LengthSquared => X * X + Y * Y + Z * Z;
            public double Length => Math.Sqrt(LengthSquared);

            public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vec3 operator *(double s, Vec3 v) => new(s * v.X, s * v.Y, s * v.Z);
            public static Vec3 operator /(Vec3 v, double s) => new(v.X / s, v.Y / s, v.Z / s);

            public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

            public static Vec3 Cross(Vec3 a, Vec3 b) => new(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private readonly struct Matrix3x3(
            double m00, double m01, double m02,
            double m10, double m11, double m12,
            double m20, double m21, double m22)
        {
            public readonly double M00 = m00, M01 = m01, M02 = m02;
            public readonly double M10 = m10, M11 = m11, M12 = m12;
            public readonly double M20 = m20, M21 = m21, M22 = m22;

            public static Matrix3x3 RotationX(double angle)
            {
                (double s, double c) = Math.SinCos(angle);
                return new(
                    1d, 0d, 0d,
                    0d, c, -s,
                    0d, s,  c);
            }

            public static Matrix3x3 RotationZ(double angle)
            {
                (double s, double c) = Math.SinCos(angle);
                return new(
                    c, -s, 0d,
                    s,  c, 0d,
                    0d, 0d, 1d);
            }

            public static Vec3 operator *(Matrix3x3 m, Vec3 v) => new(
                m.M00 * v.X + m.M01 * v.Y + m.M02 * v.Z,
                m.M10 * v.X + m.M11 * v.Y + m.M12 * v.Z,
                m.M20 * v.X + m.M21 * v.Y + m.M22 * v.Z);

            public Vec3 MultiplyTranspose(Vec3 v) => new(
                M00 * v.X + M10 * v.Y + M20 * v.Z,
                M01 * v.X + M11 * v.Y + M21 * v.Z,
                M02 * v.X + M12 * v.Y + M22 * v.Z);

            public static Matrix3x3 operator *(Matrix3x3 a, Matrix3x3 b) => new(
                a.M00 * b.M00 + a.M01 * b.M10 + a.M02 * b.M20,
                a.M00 * b.M01 + a.M01 * b.M11 + a.M02 * b.M21,
                a.M00 * b.M02 + a.M01 * b.M12 + a.M02 * b.M22,

                a.M10 * b.M00 + a.M11 * b.M10 + a.M12 * b.M20,
                a.M10 * b.M01 + a.M11 * b.M11 + a.M12 * b.M21,
                a.M10 * b.M02 + a.M11 * b.M12 + a.M12 * b.M22,

                a.M20 * b.M00 + a.M21 * b.M10 + a.M22 * b.M20,
                a.M20 * b.M01 + a.M21 * b.M11 + a.M22 * b.M21,
                a.M20 * b.M02 + a.M21 * b.M12 + a.M22 * b.M22);
        }
    }
}
