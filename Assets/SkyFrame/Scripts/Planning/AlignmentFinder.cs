using System;
using System.Collections.Generic;
using SkyFrame.Astro;

namespace SkyFrame.Planning
{
    public enum Body { Sun, Moon }

    /// <summary>One moment when the sun or moon lines up with the landmark from the chosen spot.</summary>
    public struct Alignment
    {
        public Body Body;
        public DateTime Utc;
        public SkyPosition Position;
        /// <summary>How far (degrees) the body is from the exact line of sight.</summary>
        public double AzimuthError;
        /// <summary>0 = at the base, 1 = at the top of the landmark as seen from the spot.</summary>
        public double HeightFraction;
    }

    /// <summary>
    /// Finds when the sun or moon will appear behind a landmark for a photographer
    /// standing at a given bearing and distance from it.
    /// </summary>
    public static class AlignmentFinder
    {
        /// <summary>
        /// Bearing (degrees from north) the photographer looks along to see the landmark,
        /// when they stand <paramref name="standBearingFromLandmark"/> away from it.
        /// </summary>
        public static double ViewBearing(double standBearingFromLandmark) => (standBearingFromLandmark + 180.0) % 360.0;

        /// <summary>Apparent angular height (degrees) of the landmark top from the spot.</summary>
        public static double LandmarkAngularHeight(float heightMeters, float distanceMeters) =>
            Math.Atan2(heightMeters, Math.Max(1f, distanceMeters)) * 180.0 / Math.PI;

        public static SkyPosition Position(Body body, DateTime utc, Landmark lm) =>
            body == Body.Sun ? SunMoonCalculator.Sun(utc, lm.Latitude, lm.Longitude)
                             : SunMoonCalculator.Moon(utc, lm.Latitude, lm.Longitude);

        /// <summary>
        /// Scans forward from <paramref name="startUtc"/> and returns the best moment of each
        /// alignment window, up to <paramref name="maxResults"/>.
        /// </summary>
        public static List<Alignment> Find(Body body, Landmark lm, double standBearingFromLandmark,
            float distanceMeters, DateTime startUtc, int days = 60, int maxResults = 5,
            double azimuthTolerance = 1.5, int stepMinutes = 2)
        {
            var results = new List<Alignment>();
            double view = ViewBearing(standBearingFromLandmark);
            double top = LandmarkAngularHeight(lm.HeightMeters, distanceMeters);
            // Allow the body to sit a little above the top, which is the classic "moon on the spire" shot.
            double maxAlt = top + 1.0;

            bool inWindow = false;
            Alignment best = default;
            DateTime end = startUtc.AddDays(days);

            for (DateTime t = startUtc; t < end && results.Count < maxResults; t = t.AddMinutes(stepMinutes))
            {
                SkyPosition p = Position(body, t, lm);
                double azErr = AngleDiff(p.Azimuth, view);
                bool hit = azErr <= azimuthTolerance && p.Altitude >= -0.5 && p.Altitude <= maxAlt;

                if (hit)
                {
                    if (!inWindow || azErr < best.AzimuthError)
                    {
                        best = new Alignment
                        {
                            Body = body,
                            Utc = t,
                            Position = p,
                            AzimuthError = azErr,
                            HeightFraction = top > 0 ? Math.Clamp(p.Altitude / top, 0, 1.5) : 0,
                        };
                    }
                    inWindow = true;
                }
                else if (inWindow)
                {
                    results.Add(best);
                    inWindow = false;
                }
            }

            if (inWindow && results.Count < maxResults) results.Add(best);
            return results;
        }

        public static double AngleDiff(double a, double b)
        {
            double d = Math.Abs(a - b) % 360.0;
            return d > 180.0 ? 360.0 - d : d;
        }

        public static string Compass(double bearing)
        {
            string[] names = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };
            int i = (int)Math.Round(((bearing % 360) + 360) % 360 / 22.5) % 16;
            return names[i];
        }
    }
}
