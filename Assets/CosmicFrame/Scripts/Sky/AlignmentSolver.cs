using System;
using CosmicFrame.Astro;
using UnityEngine;

namespace CosmicFrame
{
    public enum SkyBody { Sun, Moon }

    /// <summary>Where to stand, and for how long the shot lasts.</summary>
    public struct AlignmentResult
    {
        /// <summary>False when the body is too low or below the target height (no ground spot exists).</summary>
        public bool Valid;
        /// <summary>Standing spot relative to the map centre, in metres: x = east, y = up, z = north.</summary>
        public Vector3 StandPointM;
        /// <summary>Ground distance from the target to the standing spot, in metres.</summary>
        public float DistanceM;
        public double BodyAzimuthDeg;
        public double BodyAltitudeDeg;
        public double BodyDiameterDeg;
        /// <summary>Minutes of the local day between which the body's disc covers the target as seen from the spot.</summary>
        public float WindowStartMinute, WindowEndMinute;
        /// <summary>Focal length (35 mm full frame) at which the body's disc fills a third of the short side of the frame.</summary>
        public float SuggestedFocalMm;
    }

    /// <summary>
    /// Finds the spot from which the sun or moon appears exactly behind a chosen point (for example a
    /// spire tip) at a given time. Flat-ground maths; the caller can refine the spot against terrain.
    /// All positions are metres in the map's local frame: x = east, y = up (above the map centre's ground), z = north.
    /// </summary>
    public static class AlignmentSolver
    {
        public const float EyeHeightM = 1.6f;

        public static SkyPosition BodyAt(PlanState plan, SkyBody body, float minuteOfDay)
        {
            DateTime utc = plan.UtcAt(minuteOfDay);
            return body == SkyBody.Sun
                ? SunMoon.Sun(utc, plan.latitude, plan.longitude, plan.groundHeightM)
                : SunMoon.Moon(utc, plan.latitude, plan.longitude, plan.groundHeightM);
        }

        /// <param name="targetM">Target point (e.g. spire tip) in map metres.</param>
        /// <param name="groundYM">Ground height at the expected standing area, in map metres.</param>
        public static AlignmentResult Solve(PlanState plan, SkyBody body, Vector3 targetM, float minuteOfDay, float groundYM = 0f)
        {
            var r = new AlignmentResult();
            SkyPosition p = BodyAt(plan, body, minuteOfDay);
            r.BodyAzimuthDeg = p.AzimuthDeg;
            r.BodyAltitudeDeg = p.AltitudeDeg;
            r.BodyDiameterDeg = p.AngularDiameterDeg;

            float rise = targetM.y - (groundYM + EyeHeightM);
            // Below about 0.3 degrees the line of sight skims the ground and the spot runs off to infinity.
            if (p.AltitudeDeg < 0.3 || rise <= 0f) return r;

            float dist = rise / Mathf.Tan((float)p.AltitudeDeg * Mathf.Deg2Rad);
            Vector3 dir = SkyDome.LocalDirection(p.AzimuthDeg, 0.0); // horizontal bearing of the body
            Vector3 stand = new Vector3(targetM.x, groundYM, targetM.z) - dir * dist;

            r.Valid = true;
            r.StandPointM = stand;
            r.DistanceM = dist;

            // Frame short side is 24 mm; disc should span about a third of it.
            float discRad = (float)p.AngularDiameterDeg * Mathf.Deg2Rad;
            r.SuggestedFocalMm = 8f / (2f * Mathf.Tan(discRad * 0.5f));

            Window(plan, body, targetM, stand, minuteOfDay, out r.WindowStartMinute, out r.WindowEndMinute);
            return r;
        }

        /// <summary>Angle in degrees between the body's centre and the target, as seen from an eye at the standing spot.</summary>
        public static float SeparationDeg(PlanState plan, SkyBody body, Vector3 targetM, Vector3 standM, float minuteOfDay)
        {
            SkyPosition p = BodyAt(plan, body, minuteOfDay);
            Vector3 eye = standM + Vector3.up * EyeHeightM;
            Vector3 toTarget = (targetM - eye).normalized;
            Vector3 toBody = SkyDome.LocalDirection(p.AzimuthDeg, p.AltitudeDeg);
            // Cross and dot together: the usual arccosine cannot tell angles under about 0.02 degrees apart.
            return Mathf.Atan2(Vector3.Cross(toTarget, toBody).magnitude, Vector3.Dot(toTarget, toBody)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// For a photographer who stays on one spot: the minute of the day at which the body comes closest to
        /// the target, and how close that is. Coarse search over the day, then a fine one around the best.
        /// </summary>
        public static bool ClosestApproach(PlanState plan, SkyBody body, Vector3 targetM, Vector3 standM, out float minute, out float separationDeg)
        {
            minute = 0f;
            separationDeg = float.MaxValue;
            for (float m = 0f; m < 1440f; m += 2f)
            {
                float s = SeparationDeg(plan, body, targetM, standM, m);
                if (s < separationDeg) { separationDeg = s; minute = m; }
            }
            if (separationDeg == float.MaxValue) return false;
            float from = Mathf.Max(0f, minute - 2f), to = Mathf.Min(1439.95f, minute + 2f);
            for (float m = from; m <= to; m += 0.05f)
            {
                float s = SeparationDeg(plan, body, targetM, standM, m);
                if (s < separationDeg) { separationDeg = s; minute = m; }
            }
            return true;
        }

        public static void Window(PlanState plan, SkyBody body, Vector3 targetM, Vector3 standM, float centreMinute,
            out float start, out float end)
        {
            float radius = (float)BodyAt(plan, body, centreMinute).AngularDiameterDeg * 0.5f;
            const float step = 0.1f; // 6 seconds
            start = end = centreMinute;
            for (float m = centreMinute; m >= Mathf.Max(0f, centreMinute - 30f); m -= step)
            {
                if (SeparationDeg(plan, body, targetM, standM, m) > radius) break;
                start = m;
            }
            for (float m = centreMinute; m <= Mathf.Min(1439.9f, centreMinute + 30f); m += step)
            {
                if (SeparationDeg(plan, body, targetM, standM, m) > radius) break;
                end = m;
            }
        }
    }
}
