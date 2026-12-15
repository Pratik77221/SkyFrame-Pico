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
        /// <summary>For "where to stand" results: bearing from the landmark to the spot, in degrees.</summary>
        public double? StandBearing;
        /// <summary>For "where to stand" results: distance from the landmark to the spot, in metres.</summary>
        public float? DistanceMeters;
        /// <summary>Moon illumination (0..1) at the time, for moon results.</summary>
        public double Illumination;
    }

    /// <summary>Where to stand so the sun or moon sits exactly on top of a landmark.</summary>
    public struct ShotSpot
    {
        public bool Possible;
        /// <summary>Bearing from the landmark to the spot, in degrees from north.</summary>
        public double StandBearing;
        /// <summary>Distance from the landmark to the spot, in metres.</summary>
        public float DistanceMeters;
        /// <summary>Why no spot is possible, when <see cref="Possible"/> is false.</summary>
        public string Reason;
    }

    /// <summary>
    /// Works backwards from the sky: for a given moment, finds where a photographer must stand
    /// so the sun or moon appears on top of the landmark, and searches for the best such moments.
    /// </summary>
    public static class ShotPlanner
    {
        public const float MinDistance = 150f;
        public const float MaxDistance = 15000f;

        /// <summary>
        /// The spot is directly opposite the body's azimuth, at the distance where the landmark
        /// top appears at the body's altitude: distance = height / tan(altitude).
        /// </summary>
        public static ShotSpot SpotFor(Landmark lm, SkyPosition body)
        {
            if (body.Altitude < 0.3)
                return new ShotSpot { Reason = "It is below the horizon at this time." };

            double distance = lm.HeightMeters / Math.Tan(body.Altitude * Math.PI / 180.0);
            if (distance < MinDistance)
                return new ShotSpot { Reason = $"It is too high ({body.Altitude:0}°): you would need to stand {distance:0} m away." };
            if (distance > MaxDistance)
                return new ShotSpot { Reason = $"It is very low: you would need to stand {distance / 1000:0.0} km away." };

            return new ShotSpot
            {
                Possible = true,
                StandBearing = (body.Azimuth + 180.0) % 360.0,
                DistanceMeters = (float)distance,
            };
        }

        /// <summary>
        /// Searches for photogenic "on top of the landmark" moments over the next days.
        /// Moon: at least 85% lit, low in the sky, during golden or blue hour (the sky still has colour).
        /// Sun: low golden-hour sun. Returns the best moment of each evening/morning window.
        /// </summary>
        public static List<Alignment> FindShots(Body body, Landmark lm, DateTime startUtc, int days = 45, int maxResults = 4)
        {
            var results = new List<Alignment>();
            DateTime end = startUtc.AddDays(days);
            Alignment best = default;
            double bestScore = double.MaxValue;
            bool inWindow = false;

            for (DateTime t = startUtc; t < end && results.Count < maxResults; t = t.AddMinutes(5))
            {
                SkyPosition p = AlignmentFinder.Position(body, t, lm);
                SkyPosition sun = body == Body.Sun ? p : SunMoonCalculator.Sun(t, lm.Latitude, lm.Longitude);
                double illum = body == Body.Moon ? SunMoonCalculator.MoonIllumination(t) : 1.0;

                bool good;
                double score;
                if (body == Body.Moon)
                {
                    good = illum >= 0.85 && p.Altitude >= 1 && p.Altitude <= 12 && sun.Altitude <= 6 && sun.Altitude >= -8;
                    // Best when the sun is just below the horizon and the moon is fullest.
                    score = Math.Abs(sun.Altitude + 2) + (1 - illum) * 20;
                }
                else
                {
                    good = p.Altitude >= 1 && p.Altitude <= 6;
                    score = Math.Abs(p.Altitude - 3);
                }

                ShotSpot spot = good ? SpotFor(lm, p) : default;
                good &= spot.Possible;

                if (good)
                {
                    if (!inWindow || score < bestScore)
                    {
                        bestScore = score;
                        best = new Alignment
                        {
                            Body = body,
                            Utc = t,
                            Position = p,
                            HeightFraction = 1,
                            StandBearing = spot.StandBearing,
                            DistanceMeters = spot.DistanceMeters,
                            Illumination = illum,
                        };
                    }
                    inWindow = true;
                }
                else if (inWindow)
                {
                    results.Add(best);
                    inWindow = false;
                    bestScore = double.MaxValue;
                }
            }

            if (inWindow && results.Count < maxResults) results.Add(best);
            return results;
        }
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
