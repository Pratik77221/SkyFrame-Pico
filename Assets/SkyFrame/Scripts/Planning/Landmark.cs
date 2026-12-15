using System;

namespace SkyFrame.Planning
{
    /// <summary>Daylight saving rules used by the built-in landmarks.</summary>
    public enum DstRule
    {
        /// <summary>No daylight saving time.</summary>
        None,
        /// <summary>European Union and UK: last Sunday of March to last Sunday of October, 01:00 UTC.</summary>
        Europe,
        /// <summary>United States: second Sunday of March to first Sunday of November, 02:00 local.</summary>
        UnitedStates,
        /// <summary>South-east Australia: first Sunday of October to first Sunday of April, 02:00 standard time.</summary>
        AustraliaSouthEast,
    }

    /// <summary>A famous building the user can plan a shot around.</summary>
    [Serializable]
    public class Landmark
    {
        public string Name;
        public string City;
        public double Latitude;
        public double Longitude;
        /// <summary>Height of the landmark in metres.</summary>
        public float HeightMeters;
        /// <summary>Standard-time UTC offset in hours.</summary>
        public double UtcOffsetHours;
        public DstRule Dst;

        public Landmark(string name, string city, double lat, double lon, float height, double utcOffset, DstRule dst = DstRule.None)
        {
            Name = name;
            City = city;
            Latitude = lat;
            Longitude = lon;
            HeightMeters = height;
            UtcOffsetHours = utcOffset;
            Dst = dst;
        }

        /// <summary>True when daylight saving time is in effect at this UTC moment.</summary>
        public bool IsDaylightSaving(DateTime utc) => TimeZoneRules.IsDst(Dst, utc, UtcOffsetHours);

        /// <summary>UTC offset in hours at this moment, including daylight saving.</summary>
        public double OffsetAt(DateTime utc) => UtcOffsetHours + (IsDaylightSaving(utc) ? 1 : 0);

        public DateTime ToLocal(DateTime utc) => utc.AddHours(OffsetAt(utc));

        /// <summary>Converts local wall-clock time to UTC. In the repeated hour after a change, the later moment is used.</summary>
        public DateTime ToUtc(DateTime local)
        {
            DateTime utc = local.AddHours(-UtcOffsetHours);
            return IsDaylightSaving(utc.AddHours(-1)) ? utc.AddHours(-1) : utc;
        }
    }

    /// <summary>Daylight saving transition dates, computed for any year.</summary>
    public static class TimeZoneRules
    {
        public static bool IsDst(DstRule rule, DateTime utc, double standardOffset)
        {
            int y = utc.Year;
            switch (rule)
            {
                case DstRule.Europe:
                    return utc >= LastSunday(y, 3).AddHours(1) && utc < LastSunday(y, 10).AddHours(1);

                case DstRule.UnitedStates:
                {
                    // 02:00 local standard time -> UTC; ends at 02:00 local daylight time (= 01:00 standard).
                    DateTime start = NthSunday(y, 3, 2).AddHours(2 - standardOffset);
                    DateTime end = NthSunday(y, 11, 1).AddHours(1 - standardOffset);
                    return utc >= start && utc < end;
                }

                case DstRule.AustraliaSouthEast:
                {
                    // Southern hemisphere: summer time spans the new year.
                    // Starts 02:00 standard time; ends 03:00 daylight time (= 02:00 standard).
                    DateTime end = NthSunday(y, 4, 1).AddHours(2 - standardOffset);
                    DateTime start = NthSunday(y, 10, 1).AddHours(2 - standardOffset);
                    return utc < end || utc >= start;
                }

                default:
                    return false;
            }
        }

        /// <summary>Midnight (as a plain date) of the last Sunday of the month.</summary>
        public static DateTime LastSunday(int year, int month)
        {
            var d = new DateTime(year, month, DateTime.DaysInMonth(year, month));
            return d.AddDays(-(int)d.DayOfWeek);
        }

        /// <summary>Midnight (as a plain date) of the n-th Sunday of the month (n starts at 1).</summary>
        public static DateTime NthSunday(int year, int month, int n)
        {
            var first = new DateTime(year, month, 1);
            int toSunday = ((int)DayOfWeek.Sunday - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(toSunday + 7 * (n - 1));
        }
    }

    /// <summary>Built-in landmark list. Coordinates and heights are approximate public figures.</summary>
    public static class Landmarks
    {
        public static readonly Landmark[] All =
        {
            new Landmark("Eiffel Tower", "Paris", 48.8584, 2.2945, 330f, 1, DstRule.Europe),
            new Landmark("Empire State Building", "New York", 40.7484, -73.9857, 443f, -5, DstRule.UnitedStates),
            new Landmark("Taj Mahal", "Agra", 27.1751, 78.0421, 73f, 5.5),
            new Landmark("Burj Khalifa", "Dubai", 25.1972, 55.2744, 828f, 4),
            new Landmark("Elizabeth Tower (Big Ben)", "London", 51.5007, -0.1246, 96f, 0, DstRule.Europe),
            new Landmark("Sydney Opera House", "Sydney", -33.8568, 151.2153, 65f, 10, DstRule.AustraliaSouthEast),
            new Landmark("Colosseum", "Rome", 41.8902, 12.4922, 48f, 1, DstRule.Europe),
            new Landmark("Golden Gate Bridge (south tower)", "San Francisco", 37.8199, -122.4783, 227f, -8, DstRule.UnitedStates),
        };
    }
}
