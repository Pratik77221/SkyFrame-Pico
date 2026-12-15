using System;
using SkyFrame.Astro;

namespace SkyFrame.Planning
{
    /// <summary>
    /// Sun events for one local calendar day at a landmark: sunrise, sunset,
    /// and the golden and blue hour windows photographers plan around.
    /// All times are UTC; null means the event does not happen that day
    /// (for example near the poles, or when the sun never rises high enough).
    /// </summary>
    public struct DayLight
    {
        // Apparent altitude thresholds in degrees (refraction is already included in the sun position).
        public const double SunriseAltitude = -0.27;  // upper limb on the horizon (semi-diameter ≈ 0.27°)
        public const double GoldenHigh = 6.0;
        public const double GoldenLow = -4.0;
        public const double BlueLow = -6.0;

        public DateTime? BlueMorningStart, GoldenMorningStart, Sunrise, GoldenMorningEnd;
        public DateTime? GoldenEveningStart, Sunset, GoldenEveningEnd, BlueEveningEnd;

        /// <summary>Computes the sun events for the local date that contains <paramref name="utc"/>.</summary>
        public static DayLight For(Landmark lm, DateTime utc)
        {
            DateTime startUtc = lm.ToUtc(lm.ToLocal(utc).Date);
            DateTime endUtc = lm.ToUtc(lm.ToLocal(utc).Date.AddDays(1));

            var result = new DayLight();
            DateTime prevT = startUtc;
            double prevAlt = Altitude(lm, prevT);

            // 2-minute steps, refined to the nearest ~10 seconds by bisection.
            for (DateTime t = startUtc.AddMinutes(2); t <= endUtc; t = t.AddMinutes(2))
            {
                double alt = Altitude(lm, t);
                bool rising = alt > prevAlt;

                if (rising)
                {
                    Cross(ref result.BlueMorningStart, BlueLow, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.GoldenMorningStart, GoldenLow, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.Sunrise, SunriseAltitude, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.GoldenMorningEnd, GoldenHigh, lm, prevT, prevAlt, t, alt);
                }
                else
                {
                    Cross(ref result.GoldenEveningStart, GoldenHigh, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.Sunset, SunriseAltitude, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.GoldenEveningEnd, GoldenLow, lm, prevT, prevAlt, t, alt);
                    Cross(ref result.BlueEveningEnd, BlueLow, lm, prevT, prevAlt, t, alt);
                }

                prevT = t;
                prevAlt = alt;
            }
            return result;
        }

        static double Altitude(Landmark lm, DateTime utc) => SunMoonCalculator.Sun(utc, lm.Latitude, lm.Longitude).Altitude;

        /// <summary>Records the first time the altitude crosses <paramref name="threshold"/> between two samples.</summary>
        static void Cross(ref DateTime? slot, double threshold, Landmark lm, DateTime t0, double a0, DateTime t1, double a1)
        {
            if (slot.HasValue) return;
            if ((a0 - threshold) * (a1 - threshold) > 0 || a0 == a1) return;

            for (int i = 0; i < 4; i++)
            {
                DateTime mid = t0 + TimeSpan.FromTicks((t1 - t0).Ticks / 2);
                double am = Altitude(lm, mid);
                if ((a0 - threshold) * (am - threshold) <= 0) { t1 = mid; a1 = am; }
                else { t0 = mid; a0 = am; }
            }
            slot = t0 + TimeSpan.FromTicks((t1 - t0).Ticks / 2);
        }

        /// <summary>Formats a UTC time as local HH:mm at the landmark, or "--:--" when it does not happen.</summary>
        public static string Local(Landmark lm, DateTime? utc) => utc.HasValue ? lm.ToLocal(utc.Value).ToString("HH:mm") : "--:--";
    }
}
