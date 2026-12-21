using System;

namespace CosmicFrame.Astro
{
    /// <summary>Position of a body in the local sky of an observer.</summary>
    public struct SkyPosition
    {
        /// <summary>Compass bearing in degrees, 0 = north, 90 = east.</summary>
        public double AzimuthDeg;
        /// <summary>Apparent altitude in degrees above the horizon (includes atmospheric refraction).</summary>
        public double AltitudeDeg;
        /// <summary>Geometric altitude in degrees (no refraction), as seen from the observer.</summary>
        public double TrueAltitudeDeg;
        /// <summary>Distance from the observer's planet centre in kilometres.</summary>
        public double DistanceKm;
        /// <summary>Apparent angular diameter of the disc in degrees.</summary>
        public double AngularDiameterDeg;
    }

    /// <summary>Phase information for the Moon.</summary>
    public struct MoonPhase
    {
        /// <summary>Illuminated fraction of the disc, 0 (new) to 1 (full).</summary>
        public double IlluminatedFraction;
        /// <summary>True while the illuminated fraction is growing.</summary>
        public bool Waxing;
    }

    /// <summary>
    /// Sun and Moon positions computed on-device (no network).
    /// Algorithms follow Jean Meeus, "Astronomical Algorithms" (2nd ed.): chapter 25 (Sun),
    /// chapter 47 (Moon, truncated periodic series), chapter 22 (nutation), chapter 40
    /// (topocentric parallax) and chapter 16 (refraction, Saemundsson).
    /// Expected accuracy: Sun ~0.01 deg, Moon ~0.01-0.02 deg — well inside the Moon's 0.5 deg disc.
    /// </summary>
    public static class SunMoon
    {
        const double Deg2Rad = Math.PI / 180.0;
        const double Rad2Deg = 180.0 / Math.PI;
        const double EarthRadiusKm = 6378.14;
        const double AuKm = 149597870.7;
        const double SunRadiusKm = 695700.0;
        const double MoonRadiusKm = 1737.4;

        /// <summary>Difference between Terrestrial Time and UT in seconds (near-constant for 2015-2035).</summary>
        public const double DeltaTSeconds = 69.2;

        // ---------------------------------------------------------------- time

        public static double JulianDay(DateTime utc)
        {
            if (utc.Kind == DateTimeKind.Local) utc = utc.ToUniversalTime();
            // 1970-01-01T00:00:00Z is JD 2440587.5
            return 2440587.5 + (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds / 86400.0;
        }

        static double Norm360(double d)
        {
            d %= 360.0;
            return d < 0 ? d + 360.0 : d;
        }

        static double Sin(double deg) => Math.Sin(deg * Deg2Rad);
        static double Cos(double deg) => Math.Cos(deg * Deg2Rad);

        // ---------------------------------------------------------------- nutation / obliquity

        static void Nutation(double T, out double dPsiDeg, out double dEpsDeg, out double eps0Deg)
        {
            double omega = 125.04452 - 1934.136261 * T;
            double L = 280.4665 + 36000.7698 * T;
            double Lp = 218.3165 + 481267.8813 * T;
            dPsiDeg = (-17.20 * Sin(omega) - 1.32 * Sin(2 * L) - 0.23 * Sin(2 * Lp) + 0.21 * Sin(2 * omega)) / 3600.0;
            dEpsDeg = (9.20 * Cos(omega) + 0.57 * Cos(2 * L) + 0.10 * Cos(2 * Lp) - 0.09 * Cos(2 * omega)) / 3600.0;
            eps0Deg = 23.4392911 - 0.0130042 * T - 1.64e-7 * T * T + 5.036e-7 * T * T * T;
        }

        static void EclipticToEquatorial(double lambdaDeg, double betaDeg, double epsDeg, out double raDeg, out double decDeg)
        {
            double sl = Sin(lambdaDeg), cl = Cos(lambdaDeg);
            double sb = Sin(betaDeg), cb = Cos(betaDeg);
            double se = Sin(epsDeg), ce = Cos(epsDeg);
            raDeg = Norm360(Math.Atan2(sl * ce - (sb / cb) * se, cl) * Rad2Deg);
            decDeg = Math.Asin(sb * ce + cb * se * sl) * Rad2Deg;
        }

        // ---------------------------------------------------------------- Sun (geocentric, apparent)

        /// <summary>Apparent geocentric right ascension / declination of the Sun (degrees) and distance (km).</summary>
        public static void SunEquatorial(double jde, out double raDeg, out double decDeg, out double distanceKm)
        {
            double T = (jde - 2451545.0) / 36525.0;
            double L0 = 280.46646 + 36000.76983 * T + 0.0003032 * T * T;
            double M = 357.52911 + 35999.05029 * T - 0.0001537 * T * T;
            double e = 0.016708634 - 0.000042037 * T - 0.0000001267 * T * T;
            double C = (1.914602 - 0.004817 * T - 0.000014 * T * T) * Sin(M)
                     + (0.019993 - 0.000101 * T) * Sin(2 * M)
                     + 0.000289 * Sin(3 * M);
            double trueLong = L0 + C;
            double nu = M + C;
            double R = 1.000001018 * (1 - e * e) / (1 + e * Cos(nu));

            Nutation(T, out double dPsi, out double dEps, out double eps0);
            double lambda = trueLong - 0.00569 + dPsi; // aberration + nutation
            EclipticToEquatorial(lambda, 0.0, eps0 + dEps, out raDeg, out decDeg);
            distanceKm = R * AuKm;
        }

        // ---------------------------------------------------------------- Moon (geocentric, apparent)

        // Meeus table 47.A (largest terms): D, M, M', F, sigma-l (1e-6 deg), sigma-r (1e-3 km)
        static readonly int[,] LR =
        {
            {0, 0, 1, 0, 6288774, -20905355}, {2, 0, -1, 0, 1274027, -3699111}, {2, 0, 0, 0, 658314, -2955968},
            {0, 0, 2, 0, 213618, -569925}, {0, 1, 0, 0, -185116, 48888}, {0, 0, 0, 2, -114332, -3149},
            {2, 0, -2, 0, 58793, 246158}, {2, -1, -1, 0, 57066, -152138}, {2, 0, 1, 0, 53322, -170733},
            {2, -1, 0, 0, 45758, -204586}, {0, 1, -1, 0, -40923, -129620}, {1, 0, 0, 0, -34720, 108743},
            {0, 1, 1, 0, -30383, 104755}, {2, 0, 0, -2, 15327, 10321}, {0, 0, 1, 2, -12528, 0},
            {0, 0, 1, -2, 10980, 79661}, {4, 0, -1, 0, 10675, -34782}, {0, 0, 3, 0, 10034, -23210},
            {4, 0, -2, 0, 8548, -21636}, {2, 1, -1, 0, -7888, 24208}, {2, 1, 0, 0, -6766, 30824},
            {1, 0, -1, 0, -5163, -8379}, {1, 1, 0, 0, 4987, -16675}, {2, -1, 1, 0, 4036, -12831},
            {2, 0, 2, 0, 3994, -10445}, {4, 0, 0, 0, 3861, -11650}, {2, 0, -3, 0, 3665, 14403},
            {0, 1, -2, 0, -2689, -7003}, {2, 0, -1, 2, -2602, 0}, {2, -1, -2, 0, 2390, 10056},
            {1, 0, 1, 0, -2348, 6322}, {2, -2, 0, 0, 2236, -9884},
        };

        // Meeus table 47.B (largest terms): D, M, M', F, sigma-b (1e-6 deg)
        static readonly int[,] B =
        {
            {0, 0, 0, 1, 5128122}, {0, 0, 1, 1, 280602}, {0, 0, 1, -1, 277693}, {2, 0, 0, -1, 173237},
            {2, 0, -1, 1, 55413}, {2, 0, -1, -1, 46271}, {2, 0, 0, 1, 32573}, {0, 0, 2, 1, 17198},
            {2, 0, 1, -1, 9266}, {0, 0, 2, -1, 8822}, {2, -1, 0, -1, 8216}, {2, 0, -2, -1, 4324},
            {2, 0, 1, 1, 4200}, {2, 1, 0, -1, -3359}, {2, -1, -1, 1, 2463}, {2, -1, 0, 1, 2211},
            {2, -1, -1, -1, 2065}, {0, 1, -1, -1, -1870}, {4, 0, -1, -1, 1828}, {0, 1, 0, 1, -1794},
            {0, 0, 0, 3, -1749}, {0, 1, -1, 1, -1565}, {1, 0, 0, 1, -1491}, {0, 1, 1, 1, -1475},
            {0, 1, 1, -1, -1410}, {0, 1, 0, -1, -1344}, {1, 0, 0, -1, -1335}, {0, 0, 3, 1, 1107},
            {4, 0, 0, -1, 1021}, {4, 0, -1, 1, 833},
        };

        /// <summary>Geocentric ecliptic longitude / latitude of the Moon (degrees, mean equinox of date) and distance (km).</summary>
        public static void MoonEcliptic(double jde, out double lambdaDeg, out double betaDeg, out double distanceKm)
        {
            double T = (jde - 2451545.0) / 36525.0;
            double T2 = T * T, T3 = T2 * T, T4 = T3 * T;
            double Lp = 218.3164477 + 481267.88123421 * T - 0.0015786 * T2 + T3 / 538841.0 - T4 / 65194000.0;
            double D = 297.8501921 + 445267.1114034 * T - 0.0018819 * T2 + T3 / 545868.0 - T4 / 113065000.0;
            double M = 357.5291092 + 35999.0502909 * T - 0.0001536 * T2 + T3 / 24490000.0;
            double Mp = 134.9633964 + 477198.8675055 * T + 0.0087414 * T2 + T3 / 69699.0 - T4 / 14712000.0;
            double F = 93.2720950 + 483202.0175233 * T - 0.0036539 * T2 - T3 / 3526000.0 + T4 / 863310000.0;
            double A1 = 119.75 + 131.849 * T;
            double A2 = 53.09 + 479264.290 * T;
            double A3 = 313.45 + 481266.484 * T;
            double E = 1 - 0.002516 * T - 0.0000074 * T2;

            double sumL = 0, sumR = 0, sumB = 0;
            for (int i = 0; i < LR.GetLength(0); i++)
            {
                double arg = LR[i, 0] * D + LR[i, 1] * M + LR[i, 2] * Mp + LR[i, 3] * F;
                int m = Math.Abs(LR[i, 1]);
                double ef = m == 1 ? E : (m == 2 ? E * E : 1.0);
                sumL += LR[i, 4] * ef * Sin(arg);
                sumR += LR[i, 5] * ef * Cos(arg);
            }
            for (int i = 0; i < B.GetLength(0); i++)
            {
                double arg = B[i, 0] * D + B[i, 1] * M + B[i, 2] * Mp + B[i, 3] * F;
                int m = Math.Abs(B[i, 1]);
                double ef = m == 1 ? E : (m == 2 ? E * E : 1.0);
                sumB += B[i, 4] * ef * Sin(arg);
            }
            sumL += 3958 * Sin(A1) + 1962 * Sin(Lp - F) + 318 * Sin(A2);
            sumB += -2235 * Sin(Lp) + 382 * Sin(A3) + 175 * Sin(A1 - F) + 175 * Sin(A1 + F)
                  + 127 * Sin(Lp - Mp) - 115 * Sin(Lp + Mp);

            lambdaDeg = Norm360(Lp + sumL / 1e6);
            betaDeg = sumB / 1e6;
            distanceKm = 385000.56 + sumR / 1000.0;
        }

        /// <summary>Apparent geocentric right ascension / declination of the Moon (degrees) and distance (km).</summary>
        public static void MoonEquatorial(double jde, out double raDeg, out double decDeg, out double distanceKm)
        {
            double T = (jde - 2451545.0) / 36525.0;
            MoonEcliptic(jde, out double lambda, out double beta, out distanceKm);
            Nutation(T, out double dPsi, out double dEps, out double eps0);
            EclipticToEquatorial(lambda + dPsi, beta, eps0 + dEps, out raDeg, out decDeg);
        }

        // ---------------------------------------------------------------- observer

        /// <summary>Greenwich apparent sidereal time in degrees for a UT Julian day.</summary>
        public static double GreenwichSiderealDeg(double jdUt)
        {
            double T = (jdUt - 2451545.0) / 36525.0;
            double gmst = 280.46061837 + 360.98564736629 * (jdUt - 2451545.0) + 0.000387933 * T * T - T * T * T / 38710000.0;
            Nutation(T, out double dPsi, out double dEps, out double eps0);
            return Norm360(gmst + dPsi * Cos(eps0 + dEps));
        }

        /// <summary>Atmospheric refraction in degrees for a true altitude (Saemundsson, 10 C / 1010 hPa).</summary>
        public static double RefractionDeg(double trueAltDeg)
        {
            // The formula is meant for altitudes above about -1 deg; hold it steady below that so
            // bodies well under the horizon are not lifted unrealistically.
            double h = Math.Max(trueAltDeg, -1.0);
            double r = 1.02 / Math.Tan((h + 10.3 / (h + 5.11)) * Deg2Rad) + 0.0019279;
            if (trueAltDeg < -1.0) r *= Math.Max(0.0, 1.0 + (trueAltDeg + 1.0) / 4.0); // fade out by -5 deg
            return Math.Max(0.0, r) / 60.0;
        }

        static SkyPosition ToHorizontal(double raDeg, double decDeg, double distanceKm, double bodyRadiusKm,
            double jdUt, double latDeg, double lonEastDeg, double heightM)
        {
            double H = GreenwichSiderealDeg(jdUt) + lonEastDeg - raDeg; // local hour angle

            // Topocentric parallax (Meeus ch. 11 + 40)
            double u = Math.Atan(0.99664719 * Math.Tan(latDeg * Deg2Rad));
            double hr = heightM / 6378140.0;
            double rhoSin = 0.99664719 * Math.Sin(u) + hr * Sin(latDeg);
            double rhoCos = Math.Cos(u) + hr * Cos(latDeg);
            double sinPi = EarthRadiusKm / distanceKm;

            double cd = Cos(decDeg), sd = Sin(decDeg);
            double dAlpha = Math.Atan2(-rhoCos * sinPi * Sin(H), cd - rhoCos * sinPi * Cos(H));
            double decT = Math.Atan2((sd - rhoSin * sinPi) * Math.Cos(dAlpha), cd - rhoCos * sinPi * Cos(H));
            double Ht = H * Deg2Rad - dAlpha;

            double phi = latDeg * Deg2Rad;
            double alt = Math.Asin(Math.Sin(phi) * Math.Sin(decT) + Math.Cos(phi) * Math.Cos(decT) * Math.Cos(Ht));
            double azSouth = Math.Atan2(Math.Sin(Ht), Math.Cos(Ht) * Math.Sin(phi) - Math.Tan(decT) * Math.Cos(phi));

            double trueAlt = alt * Rad2Deg;
            // Distance from the observer shrinks slightly as the body rises; this matters for the Moon's size.
            double topoDist = distanceKm * Math.Sqrt(Math.Max(1e-9,
                1 - 2 * sinPi * Math.Sin(alt) + sinPi * sinPi));
            return new SkyPosition
            {
                AzimuthDeg = Norm360(azSouth * Rad2Deg + 180.0),
                TrueAltitudeDeg = trueAlt,
                AltitudeDeg = trueAlt + RefractionDeg(trueAlt),
                DistanceKm = distanceKm,
                AngularDiameterDeg = 2.0 * Math.Asin(bodyRadiusKm / topoDist) * Rad2Deg,
            };
        }

        /// <summary>Sun position for an observer. Longitude is positive east; height in metres above sea level.</summary>
        public static SkyPosition Sun(DateTime utc, double latDeg, double lonEastDeg, double heightM = 0)
        {
            double jd = JulianDay(utc);
            SunEquatorial(jd + DeltaTSeconds / 86400.0, out double ra, out double dec, out double dist);
            return ToHorizontal(ra, dec, dist, SunRadiusKm, jd, latDeg, lonEastDeg, heightM);
        }

        /// <summary>Moon position for an observer. Longitude is positive east; height in metres above sea level.</summary>
        public static SkyPosition Moon(DateTime utc, double latDeg, double lonEastDeg, double heightM = 0)
        {
            double jd = JulianDay(utc);
            MoonEquatorial(jd + DeltaTSeconds / 86400.0, out double ra, out double dec, out double dist);
            return ToHorizontal(ra, dec, dist, MoonRadiusKm, jd, latDeg, lonEastDeg, heightM);
        }

        /// <summary>Illuminated fraction of the Moon and whether it is waxing (Meeus ch. 48).</summary>
        public static MoonPhase Phase(DateTime utc)
        {
            double f0 = Illumination(utc);
            double f1 = Illumination(utc.AddHours(1));
            return new MoonPhase { IlluminatedFraction = f0, Waxing = f1 >= f0 };
        }

        static double Illumination(DateTime utc)
        {
            double jde = JulianDay(utc) + DeltaTSeconds / 86400.0;
            SunEquatorial(jde, out double raS, out double decS, out double distS);
            MoonEquatorial(jde, out double raM, out double decM, out double distM);
            double cosPsi = Sin(decS) * Sin(decM) + Cos(decS) * Cos(decM) * Cos(raS - raM);
            double psi = Math.Acos(Math.Max(-1, Math.Min(1, cosPsi)));
            double i = Math.Atan2(distS * Math.Sin(psi), distM - distS * Math.Cos(psi));
            return (1 + Math.Cos(i)) / 2.0;
        }

        /// <summary>
        /// Unit direction towards a sky position in a local East-Up-North frame
        /// (x = east, y = up, z = north), which matches Unity axes under a CesiumGeoreference.
        /// </summary>
        public static void Direction(double azimuthDeg, double altitudeDeg, out double east, out double up, out double north)
        {
            double ca = Cos(altitudeDeg);
            east = Sin(azimuthDeg) * ca;
            up = Sin(altitudeDeg);
            north = Cos(azimuthDeg) * ca;
        }
    }
}
