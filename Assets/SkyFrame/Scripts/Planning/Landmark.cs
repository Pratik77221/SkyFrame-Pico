using System;

namespace SkyFrame.Planning
{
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
        /// <summary>Standard-time UTC offset in hours (daylight saving is not applied).</summary>
        public double UtcOffsetHours;

        public Landmark(string name, string city, double lat, double lon, float height, double utcOffset)
        {
            Name = name;
            City = city;
            Latitude = lat;
            Longitude = lon;
            HeightMeters = height;
            UtcOffsetHours = utcOffset;
        }

        public DateTime ToLocal(DateTime utc) => utc.AddHours(UtcOffsetHours);
        public DateTime ToUtc(DateTime local) => local.AddHours(-UtcOffsetHours);
    }

    /// <summary>Built-in landmark list. Coordinates and heights are approximate public figures.</summary>
    public static class Landmarks
    {
        public static readonly Landmark[] All =
        {
            new Landmark("Eiffel Tower", "Paris", 48.8584, 2.2945, 330f, 1),
            new Landmark("Empire State Building", "New York", 40.7484, -73.9857, 443f, -5),
            new Landmark("Taj Mahal", "Agra", 27.1751, 78.0421, 73f, 5.5),
            new Landmark("Burj Khalifa", "Dubai", 25.1972, 55.2744, 828f, 4),
            new Landmark("Elizabeth Tower (Big Ben)", "London", 51.5007, -0.1246, 96f, 0),
            new Landmark("Sydney Opera House", "Sydney", -33.8568, 151.2153, 65f, 10),
            new Landmark("Colosseum", "Rome", 41.8902, 12.4922, 48f, 1),
            new Landmark("Golden Gate Bridge (south tower)", "San Francisco", 37.8199, -122.4783, 227f, -8),
        };
    }
}
