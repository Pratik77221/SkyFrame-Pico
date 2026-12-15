using System;
using UnityEngine;

namespace SkyFrame.Astro
{
    /// <summary>Horizontal position of a body as seen from a place on Earth.</summary>
    public struct SkyPosition
    {
        /// <summary>Degrees clockwise from true north (0..360).</summary>
        public double Azimuth;
        /// <summary>Degrees above the horizon (negative = below).</summary>
        public double Altitude;

        public override string ToString() => $"az {Azimuth:0.0}°, alt {Altitude:0.0}°";
    }

    /// <summary>
    /// Low-precision sun and moon positions (after Meeus / NOAA formulas).
    /// Accurate to roughly 0.1° for the sun and ~0.5° for the moon, which is
    /// enough for planning a photograph.
    /// </summary>
    public static class SunMoonCalculator
    {
        const double Deg = Math.PI / 180.0;

        static double JulianDay(DateTime utc) => utc.ToOADate() + 2415018.5;

        static double Norm360(double x)
        {
            x %= 360.0;
            return x < 0 ? x + 360.0 : x;
        }

        static double SiderealTimeDeg(double jd, double lonDeg)
        {
            double d = jd - 2451545.0;
            return Norm360(280.46061837 + 360.98564736629 * d + lonDeg);
        }

        static SkyPosition ToHorizontal(double raDeg, double decDeg, double jd, double latDeg, double lonDeg)
        {
            double ha = (SiderealTimeDeg(jd, lonDeg) - raDeg) * Deg;
            double lat = latDeg * Deg;
            double dec = decDeg * Deg;

            double sinAlt = Math.Sin(lat) * Math.Sin(dec) + Math.Cos(lat) * Math.Cos(dec) * Math.Cos(ha);
            double alt = Math.Asin(Math.Clamp(sinAlt, -1.0, 1.0));

            double y = -Math.Sin(ha) * Math.Cos(dec);
            double x = Math.Sin(dec) * Math.Cos(lat) - Math.Cos(dec) * Math.Sin(lat) * Math.Cos(ha);
            double az = Math.Atan2(y, x);

            return new SkyPosition { Azimuth = Norm360(az / Deg), Altitude = alt / Deg };
        }

        static void EclipticToEquatorial(double lonDeg, double latDeg, double jd, out double ra, out double dec)
        {
            double t = (jd - 2451545.0) / 36525.0;
            double eps = (23.439291 - 0.0130042 * t) * Deg;
            double l = lonDeg * Deg, b = latDeg * Deg;
            ra = Norm360(Math.Atan2(Math.Sin(l) * Math.Cos(eps) - Math.Tan(b) * Math.Sin(eps), Math.Cos(l)) / Deg);
            dec = Math.Asin(Math.Sin(b) * Math.Cos(eps) + Math.Cos(b) * Math.Sin(eps) * Math.Sin(l)) / Deg;
        }

        /// <summary>Sun position for a UTC time at a latitude/longitude (east positive).</summary>
        public static SkyPosition Sun(DateTime utc, double latDeg, double lonDeg)
        {
            double jd = JulianDay(utc);
            double n = jd - 2451545.0;
            double L = Norm360(280.460 + 0.9856474 * n);
            double g = Norm360(357.528 + 0.9856003 * n) * Deg;
            double lambda = L + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g);
            EclipticToEquatorial(lambda, 0, jd, out double ra, out double dec);
            var p = ToHorizontal(ra, dec, jd, latDeg, lonDeg);
            p.Altitude += Refraction(p.Altitude);
            return p;
        }

        /// <summary>Moon position for a UTC time at a latitude/longitude (east positive).</summary>
        public static SkyPosition Moon(DateTime utc, double latDeg, double lonDeg)
        {
            double jd = JulianDay(utc);
            double d = jd - 2451545.0;

            double L = Norm360(218.316 + 13.176396 * d);   // mean longitude
            double M = Norm360(134.963 + 13.064993 * d);   // mean anomaly
            double F = Norm360(93.272 + 13.229350 * d);    // argument of latitude
            double D = Norm360(297.850 + 12.190749 * d);   // mean elongation
            double Ms = Norm360(357.529 + 0.98560028 * d); // sun mean anomaly

            double lon = L
                + 6.289 * Math.Sin(M * Deg)
                + 1.274 * Math.Sin((2 * D - M) * Deg)
                + 0.658 * Math.Sin(2 * D * Deg)
                + 0.214 * Math.Sin(2 * M * Deg)
                - 0.186 * Math.Sin(Ms * Deg)
                - 0.114 * Math.Sin(2 * F * Deg);
            double lat = 5.128 * Math.Sin(F * Deg)
                + 0.281 * Math.Sin((M + F) * Deg)
                + 0.278 * Math.Sin((M - F) * Deg);

            EclipticToEquatorial(lon, lat, jd, out double ra, out double dec);
            var p = ToHorizontal(ra, dec, jd, latDeg, lonDeg);
            // Topocentric parallax (~0.95° at the horizon) lowers the apparent altitude.
            p.Altitude -= 0.95 * Math.Cos(p.Altitude * Deg);
            p.Altitude += Refraction(p.Altitude);
            return p;
        }

        /// <summary>Apparent size of the sun in degrees (about 0.53°, slightly larger in January).</summary>
        public static double SunAngularDiameter(DateTime utc)
        {
            double d = JulianDay(utc) - 2451545.0;
            double g = Norm360(357.528 + 0.9856003 * d) * Deg;
            double distanceAu = 1.00014 - 0.01671 * Math.Cos(g) - 0.00014 * Math.Cos(2 * g);
            return 0.5332 / distanceAu;
        }

        /// <summary>
        /// Apparent size of the moon in degrees, from its distance (about 0.49° far, 0.56° near:
        /// the difference between a "micro moon" and a "super moon").
        /// </summary>
        public static double MoonAngularDiameter(DateTime utc)
        {
            double d = JulianDay(utc) - 2451545.0;
            double M = Norm360(134.963 + 13.064993 * d) * Deg;
            double D = Norm360(297.850 + 12.190749 * d) * Deg;
            double distanceKm = 385001 - 20905 * Math.Cos(M) - 3699 * Math.Cos(2 * D - M) - 2956 * Math.Cos(2 * D);
            return 2.0 * Math.Asin(1737.4 / distanceKm) / Deg;
        }

        /// <summary>Illuminated fraction of the moon (0 = new, 1 = full).</summary>
        public static double MoonIllumination(DateTime utc)
        {
            double d = JulianDay(utc) - 2451545.0;
            double D = Norm360(297.850 + 12.190749 * d) * Deg;
            return (1 - Math.Cos(D)) / 2.0;
        }

        /// <summary>Moon phase name for display.</summary>
        public static string MoonPhaseName(DateTime utc)
        {
            double d = JulianDay(utc) - 2451545.0;
            double age = Norm360(297.850 + 12.190749 * d); // 0 new, 180 full
            if (age < 22.5 || age >= 337.5) return "New Moon";
            if (age < 67.5) return "Waxing Crescent";
            if (age < 112.5) return "First Quarter";
            if (age < 157.5) return "Waxing Gibbous";
            if (age < 202.5) return "Full Moon";
            if (age < 247.5) return "Waning Gibbous";
            if (age < 292.5) return "Last Quarter";
            return "Waning Crescent";
        }

        /// <summary>Atmospheric refraction in degrees for an apparent altitude (Bennett).</summary>
        static double Refraction(double altDeg)
        {
            if (altDeg < -1.0) return 0;
            double r = 1.02 / Math.Tan((altDeg + 10.3 / (altDeg + 5.11)) * Deg) / 60.0;
            return Math.Max(0, r);
        }

        /// <summary>Converts azimuth/altitude to a Unity direction (+Z = north, +X = east, +Y = up).</summary>
        public static Vector3 ToDirection(SkyPosition p)
        {
            float az = (float)(p.Azimuth * Deg);
            float alt = (float)(p.Altitude * Deg);
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(alt), Mathf.Sin(alt), Mathf.Cos(az) * Mathf.Cos(alt));
        }

        /// <summary>Light conditions label for photographers, from the sun altitude.</summary>
        public static string LightLabel(double sunAltitude)
        {
            if (sunAltitude > 6) return "Daylight";
            if (sunAltitude > -4) return "Golden hour";
            if (sunAltitude > -6) return "Blue hour";
            if (sunAltitude > -18) return "Twilight";
            return "Night";
        }
    }
}
