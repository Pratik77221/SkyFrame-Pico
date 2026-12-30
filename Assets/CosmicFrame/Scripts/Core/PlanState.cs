using System;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// The single source of truth for what the user is planning: where, how much area, and when.
    /// Everything else (map, sky dome, alignment, UI) listens to <see cref="Changed"/>.
    /// </summary>
    public class PlanState : MonoBehaviour
    {
        [Header("Place")]
        public string placeName = "Gateway of India, Mumbai";
        public double latitude = 18.9220;
        public double longitude = 72.8347;
        [Tooltip("Ground height above the ellipsoid at the centre, in metres.")]
        public double groundHeightM = 0;
        [Tooltip("Local time offset from UTC in hours (India = 5.5).")]
        public float utcOffsetHours = 5.5f;
        [Tooltip("IANA time zone (for example Europe/Paris). When the device knows it, the offset follows daylight saving for the chosen date.")]
        public string timeZoneId = "Asia/Kolkata";

        [Header("Area shown on the table")]
        [Range(200f, 3000f)] public float radiusM = 1000f;

        [Header("Local date and time at the place")]
        public int year = 2026;
        [Range(1, 12)] public int month = 11;
        [Range(1, 31)] public int day = 24;
        [Range(0f, 1439.99f)] public float minuteOfDay = 18 * 60;

        /// <summary>Raised whenever place, area, date or time changes.</summary>
        public event Action Changed;

        /// <summary>Changes whenever the place or the calendar day changes (not the time of day).</summary>
        public int DayKey => HashCode.Combine(year, month, day, latitude, longitude, utcOffsetHours);

        public DateTime LocalMidnight
        {
            get
            {
                int d = Mathf.Clamp(day, 1, DateTime.DaysInMonth(year, Mathf.Clamp(month, 1, 12)));
                return new DateTime(year, Mathf.Clamp(month, 1, 12), d, 0, 0, 0, DateTimeKind.Unspecified);
            }
        }

        public DateTime LocalTime => LocalMidnight.AddMinutes(minuteOfDay);
        public DateTime Utc => UtcAt(minuteOfDay);

        public DateTime UtcAt(float minute) =>
            DateTime.SpecifyKind(LocalMidnight.AddMinutes(minute).AddHours(-utcOffsetHours), DateTimeKind.Utc);

        [Tooltip("Open on today's date and the current time at the place, instead of the date saved in the scene.")]
        public bool startAtNow = true;

        void Awake()
        {
            if (Application.isPlaying && startAtNow) SetToNow();
        }

        /// <summary>Jumps to the present moment, as a clock at the place would show it.</summary>
        public void SetToNow()
        {
            RefreshUtcOffset();
            DateTime local = DateTime.UtcNow.AddHours(utcOffsetHours);
            year = local.Year; month = local.Month; day = local.Day;
            minuteOfDay = local.Hour * 60 + local.Minute;
            RefreshUtcOffset();   // the offset can differ on that date (daylight saving)
            NotifyChanged();
        }

        /// <summary>Moves the time by some minutes, rolling into the next or previous day at midnight.</summary>
        public void StepMinutes(float delta)
        {
            float m = minuteOfDay + delta;
            int days = 0;
            while (m >= 1440f) { m -= 1440f; days++; }
            while (m < 0f) { m += 1440f; days--; }
            if (days != 0)
            {
                var d = LocalMidnight.AddDays(days);
                year = d.Year; month = d.Month; day = d.Day;
                RefreshUtcOffset();
            }
            minuteOfDay = m;
            NotifyChanged();
        }

        public void SetMinuteOfDay(float minute)
        {
            minuteOfDay = Mathf.Clamp(minute, 0f, 1439.99f);
            NotifyChanged();
        }

        public void AddDays(int days)
        {
            var d = LocalMidnight.AddDays(days);
            year = d.Year; month = d.Month; day = d.Day;
            RefreshUtcOffset();
            NotifyChanged();
        }

        /// <summary>Jumps to a calendar date, keeping the time of day. A day past the end of the month is pulled back to its last day.</summary>
        public void SetDate(int y, int m, int d)
        {
            year = Mathf.Clamp(y, 1900, 2200);
            month = Mathf.Clamp(m, 1, 12);
            day = Mathf.Clamp(d, 1, DateTime.DaysInMonth(year, month));
            RefreshUtcOffset();
            NotifyChanged();
        }

        /// <summary>Today's date at the place, as its own clocks show it.</summary>
        public DateTime TodayAtPlace
        {
            get
            {
                DateTime local = DateTime.UtcNow.AddHours(utcOffsetHours);
                return new DateTime(local.Year, local.Month, local.Day);
            }
        }

        public void SetPlace(string name, double lat, double lon, double groundHeight, float utcOffset)
        {
            // Choosing the place the map is already on keeps its measured base level.
            bool samePlace = Math.Abs(lat - latitude) < 1e-7 && Math.Abs(lon - longitude) < 1e-7;
            placeName = name; latitude = lat; longitude = lon; utcOffsetHours = utcOffset;
            if (!samePlace) groundHeightM = groundHeight;
            NotifyChanged();
        }

        public void SetPlace(string name, double lat, double lon, double groundHeight, float utcOffset, string tzId)
        {
            // Choosing the place the map is already on keeps its measured base level.
            bool samePlace = Math.Abs(lat - latitude) < 1e-7 && Math.Abs(lon - longitude) < 1e-7;
            placeName = name; latitude = lat; longitude = lon; utcOffsetHours = utcOffset;
            if (!samePlace) groundHeightM = groundHeight;
            timeZoneId = tzId;
            bool known = RefreshUtcOffset();
            Debug.Log("[CF-Place] " + name + " " + lat.ToString("F4") + ", " + lon.ToString("F4") + " zone " + tzId + " UTC offset " + utcOffsetHours
                + (known ? "" : " (fixed offset, zone not known on this device)"));
            NotifyChanged();
        }

        /// <summary>Takes the offset for the chosen date from the device time zone database, if it has the zone.</summary>
        bool RefreshUtcOffset()
        {
            if (string.IsNullOrEmpty(timeZoneId)) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (AndroidUtcOffset(timeZoneId, LocalMidnight.AddHours(12), out float hours))
            {
                utcOffsetHours = hours;
                return true;
            }
#endif
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                utcOffsetHours = (float)tz.GetUtcOffset(LocalMidnight.AddHours(12)).TotalHours;
                return true;
            }
            catch (Exception)
            {
                // Zone not known on this device: keep the fixed offset that came with the place.
                return false;
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>
        /// The offset from Android's own time zone database. .NET's lookup does not find the zones on PICO OS,
        /// which would leave every city without daylight saving.
        /// </summary>
        static bool AndroidUtcOffset(string zoneId, DateTime when, out float hours)
        {
            hours = 0f;
            try
            {
                using var zones = new AndroidJavaClass("java.util.TimeZone");
                using var zone = zones.CallStatic<AndroidJavaObject>("getTimeZone", zoneId);
                if (zone.Call<string>("getID") != zoneId) return false;   // Java answers GMT for a zone it does not know
                long ms = (long)(when - new DateTime(1970, 1, 1)).TotalMilliseconds;
                hours = zone.Call<int>("getOffset", ms) / 3600000f;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
#endif

        /// <summary>Raised just before the ground level changes, with the change in metres (new minus old).</summary>
        public event Action<double> GroundShifted;

        /// <summary>
        /// Moves the map's base level. Heights measured from the old base (the target) are corrected by
        /// whoever listens to <see cref="GroundShifted"/>, so they stay on the same real point.
        /// </summary>
        public void SetGroundHeight(double metres)
        {
            double delta = metres - groundHeightM;
            groundHeightM = metres;
            GroundShifted?.Invoke(delta);
            NotifyChanged();
        }

        public void SetRadius(float metres)
        {
            radiusM = Mathf.Clamp(metres, 200f, 3000f);
            NotifyChanged();
        }

        public void NotifyChanged() => Changed?.Invoke();

        void OnValidate()
        {
            if (Application.isPlaying) Changed?.Invoke();
        }
    }
}
