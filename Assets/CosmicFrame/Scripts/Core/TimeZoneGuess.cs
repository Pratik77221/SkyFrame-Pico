using System;

namespace CosmicFrame
{
    /// <summary>
    /// Estimates the time zone of any spot on Earth from the nearest city in a built-in list.
    /// Good for towns and landmarks; near a border, or far from every listed city, it can be off,
    /// and then the offset falls back to one worked out from the longitude.
    /// </summary>
    public static class TimeZoneGuess
    {
        public struct Zone
        {
            public string id;          // IANA id, empty when only the longitude estimate is available
            public float utcOffset;    // standard (winter) offset in hours
            public bool estimated;     // true when it came from longitude alone
        }

        struct City
        {
            public float lat, lon, offset;
            public string id;
            public City(float lat, float lon, string id, float offset) { this.lat = lat; this.lon = lon; this.id = id; this.offset = offset; }
        }

        const double MaxCityDistanceKm = 1200.0;

        static readonly City[] Cities =
        {
            // South Asia
            new City(19.08f, 72.88f, "Asia/Kolkata", 5.5f), new City(28.61f, 77.21f, "Asia/Kolkata", 5.5f),
            new City(22.57f, 88.36f, "Asia/Kolkata", 5.5f), new City(13.08f, 80.27f, "Asia/Kolkata", 5.5f),
            new City(12.97f, 77.59f, "Asia/Kolkata", 5.5f), new City(17.39f, 78.49f, "Asia/Kolkata", 5.5f),
            new City(23.02f, 72.57f, "Asia/Kolkata", 5.5f), new City(26.14f, 91.74f, "Asia/Kolkata", 5.5f),
            new City(34.08f, 74.80f, "Asia/Kolkata", 5.5f), new City(31.63f, 74.87f, "Asia/Kolkata", 5.5f),
            new City(26.91f, 70.92f, "Asia/Kolkata", 5.5f), new City(23.24f, 69.67f, "Asia/Kolkata", 5.5f),
            new City(27.72f, 85.32f, "Asia/Kathmandu", 5.75f), new City(6.93f, 79.86f, "Asia/Colombo", 5.5f),
            new City(23.81f, 90.41f, "Asia/Dhaka", 6f), new City(27.47f, 89.64f, "Asia/Thimphu", 6f),
            new City(24.86f, 67.01f, "Asia/Karachi", 5f), new City(31.55f, 74.34f, "Asia/Karachi", 5f),
            new City(33.68f, 73.05f, "Asia/Karachi", 5f), new City(34.53f, 69.17f, "Asia/Kabul", 4.5f),
            new City(4.18f, 73.51f, "Indian/Maldives", 5f),
            // Middle East and Central Asia
            new City(35.69f, 51.39f, "Asia/Tehran", 3.5f), new City(25.20f, 55.27f, "Asia/Dubai", 4f),
            new City(23.59f, 58.41f, "Asia/Muscat", 4f), new City(24.71f, 46.68f, "Asia/Riyadh", 3f),
            new City(21.49f, 39.19f, "Asia/Riyadh", 3f), new City(25.29f, 51.53f, "Asia/Qatar", 3f),
            new City(29.38f, 47.99f, "Asia/Kuwait", 3f), new City(33.31f, 44.36f, "Asia/Baghdad", 3f),
            new City(31.77f, 35.21f, "Asia/Jerusalem", 2f), new City(31.95f, 35.93f, "Asia/Amman", 3f),
            new City(33.89f, 35.50f, "Asia/Beirut", 2f), new City(33.51f, 36.28f, "Asia/Damascus", 3f),
            new City(41.01f, 28.98f, "Europe/Istanbul", 3f), new City(39.93f, 32.86f, "Europe/Istanbul", 3f),
            new City(41.72f, 44.83f, "Asia/Tbilisi", 4f), new City(40.18f, 44.51f, "Asia/Yerevan", 4f),
            new City(40.41f, 49.87f, "Asia/Baku", 4f), new City(41.30f, 69.24f, "Asia/Tashkent", 5f),
            new City(43.24f, 76.89f, "Asia/Almaty", 5f), new City(42.87f, 74.59f, "Asia/Bishkek", 6f),
            // East and South-East Asia
            new City(13.76f, 100.50f, "Asia/Bangkok", 7f), new City(21.03f, 105.85f, "Asia/Ho_Chi_Minh", 7f),
            new City(10.82f, 106.63f, "Asia/Ho_Chi_Minh", 7f), new City(11.56f, 104.92f, "Asia/Phnom_Penh", 7f),
            new City(16.87f, 96.20f, "Asia/Yangon", 6.5f), new City(3.14f, 101.69f, "Asia/Kuala_Lumpur", 8f),
            new City(1.35f, 103.82f, "Asia/Singapore", 8f), new City(-6.21f, 106.85f, "Asia/Jakarta", 7f),
            new City(-8.65f, 115.22f, "Asia/Makassar", 8f), new City(-2.53f, 140.72f, "Asia/Jayapura", 9f),
            new City(14.60f, 120.98f, "Asia/Manila", 8f), new City(22.32f, 114.17f, "Asia/Hong_Kong", 8f),
            new City(25.03f, 121.57f, "Asia/Taipei", 8f), new City(39.90f, 116.41f, "Asia/Shanghai", 8f),
            new City(31.23f, 121.47f, "Asia/Shanghai", 8f), new City(30.57f, 104.07f, "Asia/Shanghai", 8f),
            new City(23.13f, 113.26f, "Asia/Shanghai", 8f), new City(43.83f, 87.62f, "Asia/Shanghai", 8f),
            new City(29.65f, 91.14f, "Asia/Shanghai", 8f), new City(37.57f, 126.98f, "Asia/Seoul", 9f),
            new City(35.68f, 139.69f, "Asia/Tokyo", 9f), new City(34.69f, 135.50f, "Asia/Tokyo", 9f),
            new City(43.06f, 141.35f, "Asia/Tokyo", 9f), new City(47.89f, 106.91f, "Asia/Ulaanbaatar", 8f),
            // Russia
            new City(55.76f, 37.62f, "Europe/Moscow", 3f), new City(59.93f, 30.34f, "Europe/Moscow", 3f),
            new City(56.84f, 60.61f, "Asia/Yekaterinburg", 5f), new City(55.03f, 82.92f, "Asia/Novosibirsk", 7f),
            new City(52.29f, 104.30f, "Asia/Irkutsk", 8f), new City(43.12f, 131.89f, "Asia/Vladivostok", 10f),
            // Europe
            new City(51.51f, -0.13f, "Europe/London", 0f), new City(55.95f, -3.19f, "Europe/London", 0f),
            new City(53.35f, -6.26f, "Europe/Dublin", 0f), new City(38.72f, -9.14f, "Europe/Lisbon", 0f),
            new City(41.15f, -8.61f, "Europe/Lisbon", 0f), new City(40.42f, -3.70f, "Europe/Madrid", 1f),
            new City(41.39f, 2.17f, "Europe/Madrid", 1f), new City(37.39f, -5.98f, "Europe/Madrid", 1f),
            new City(43.36f, -8.41f, "Europe/Madrid", 1f), new City(48.86f, 2.35f, "Europe/Paris", 1f),
            new City(43.30f, 5.37f, "Europe/Paris", 1f), new City(50.85f, 4.35f, "Europe/Brussels", 1f),
            new City(52.37f, 4.90f, "Europe/Amsterdam", 1f), new City(52.52f, 13.40f, "Europe/Berlin", 1f),
            new City(48.14f, 11.58f, "Europe/Berlin", 1f), new City(47.38f, 8.54f, "Europe/Zurich", 1f),
            new City(41.90f, 12.50f, "Europe/Rome", 1f), new City(45.46f, 9.19f, "Europe/Rome", 1f),
            new City(48.21f, 16.37f, "Europe/Vienna", 1f), new City(50.08f, 14.44f, "Europe/Prague", 1f),
            new City(52.23f, 21.01f, "Europe/Warsaw", 1f), new City(47.50f, 19.04f, "Europe/Budapest", 1f),
            new City(55.68f, 12.57f, "Europe/Copenhagen", 1f), new City(59.91f, 10.75f, "Europe/Oslo", 1f),
            new City(59.33f, 18.07f, "Europe/Stockholm", 1f), new City(44.79f, 20.45f, "Europe/Belgrade", 1f),
            new City(60.17f, 24.94f, "Europe/Helsinki", 2f), new City(56.95f, 24.11f, "Europe/Riga", 2f),
            new City(37.98f, 23.73f, "Europe/Athens", 2f), new City(44.43f, 26.10f, "Europe/Bucharest", 2f),
            new City(42.70f, 23.32f, "Europe/Sofia", 2f), new City(50.45f, 30.52f, "Europe/Kiev", 2f),
            new City(53.90f, 27.56f, "Europe/Minsk", 3f), new City(64.15f, -21.94f, "Atlantic/Reykjavik", 0f),
            // Africa
            new City(30.04f, 31.24f, "Africa/Cairo", 2f), new City(33.57f, -7.59f, "Africa/Casablanca", 1f),
            new City(36.75f, 3.06f, "Africa/Algiers", 1f), new City(36.81f, 10.18f, "Africa/Tunis", 1f),
            new City(32.89f, 13.19f, "Africa/Tripoli", 2f), new City(6.52f, 3.38f, "Africa/Lagos", 1f),
            new City(5.60f, -0.19f, "Africa/Accra", 0f), new City(14.72f, -17.47f, "Africa/Dakar", 0f),
            new City(5.36f, -4.01f, "Africa/Abidjan", 0f), new City(-1.29f, 36.82f, "Africa/Nairobi", 3f),
            new City(9.03f, 38.74f, "Africa/Addis_Ababa", 3f), new City(-6.79f, 39.21f, "Africa/Dar_es_Salaam", 3f),
            new City(15.50f, 32.56f, "Africa/Khartoum", 2f), new City(0.35f, 32.58f, "Africa/Kampala", 3f),
            new City(-4.44f, 15.27f, "Africa/Kinshasa", 1f), new City(-8.84f, 13.23f, "Africa/Luanda", 1f),
            new City(-26.20f, 28.05f, "Africa/Johannesburg", 2f), new City(-33.92f, 18.42f, "Africa/Johannesburg", 2f),
            new City(-17.83f, 31.05f, "Africa/Harare", 2f), new City(-15.39f, 28.32f, "Africa/Lusaka", 2f),
            new City(-22.56f, 17.07f, "Africa/Windhoek", 2f), new City(-18.88f, 47.51f, "Indian/Antananarivo", 3f),
            new City(-20.16f, 57.50f, "Indian/Mauritius", 4f),
            // North America
            new City(40.71f, -74.01f, "America/New_York", -5f), new City(42.36f, -71.06f, "America/New_York", -5f),
            new City(38.91f, -77.04f, "America/New_York", -5f), new City(25.76f, -80.19f, "America/New_York", -5f),
            new City(33.75f, -84.39f, "America/New_York", -5f), new City(43.65f, -79.38f, "America/Toronto", -5f),
            new City(45.50f, -73.57f, "America/Toronto", -5f), new City(42.33f, -83.05f, "America/Detroit", -5f),
            new City(39.77f, -86.16f, "America/Indiana/Indianapolis", -5f),
            new City(41.88f, -87.63f, "America/Chicago", -6f), new City(29.76f, -95.37f, "America/Chicago", -6f),
            new City(32.78f, -96.80f, "America/Chicago", -6f), new City(44.98f, -93.27f, "America/Chicago", -6f),
            new City(29.95f, -90.07f, "America/Chicago", -6f), new City(36.16f, -86.78f, "America/Chicago", -6f),
            new City(49.90f, -97.14f, "America/Winnipeg", -6f),
            new City(39.74f, -104.99f, "America/Denver", -7f), new City(40.76f, -111.89f, "America/Denver", -7f),
            new City(35.08f, -106.65f, "America/Denver", -7f), new City(31.76f, -106.49f, "America/Denver", -7f),
            new City(51.05f, -114.07f, "America/Edmonton", -7f), new City(33.45f, -112.07f, "America/Phoenix", -7f),
            new City(35.20f, -111.65f, "America/Phoenix", -7f), new City(32.22f, -110.97f, "America/Phoenix", -7f),
            new City(34.05f, -118.24f, "America/Los_Angeles", -8f), new City(37.77f, -122.42f, "America/Los_Angeles", -8f),
            new City(47.61f, -122.33f, "America/Los_Angeles", -8f), new City(36.17f, -115.14f, "America/Los_Angeles", -8f),
            new City(32.72f, -117.16f, "America/Los_Angeles", -8f), new City(49.28f, -123.12f, "America/Vancouver", -8f),
            new City(61.22f, -149.90f, "America/Anchorage", -9f), new City(21.31f, -157.86f, "Pacific/Honolulu", -10f),
            new City(44.65f, -63.58f, "America/Halifax", -4f), new City(47.56f, -52.71f, "America/St_Johns", -3.5f),
            // Central America and the Caribbean
            new City(19.43f, -99.13f, "America/Mexico_City", -6f), new City(20.66f, -103.35f, "America/Mexico_City", -6f),
            new City(25.69f, -100.32f, "America/Monterrey", -6f), new City(21.16f, -86.85f, "America/Cancun", -5f),
            new City(32.51f, -117.04f, "America/Tijuana", -8f), new City(14.63f, -90.51f, "America/Guatemala", -6f),
            new City(9.93f, -84.08f, "America/Costa_Rica", -6f), new City(8.98f, -79.52f, "America/Panama", -5f),
            new City(23.11f, -82.37f, "America/Havana", -5f), new City(18.02f, -76.80f, "America/Jamaica", -5f),
            new City(18.49f, -69.93f, "America/Santo_Domingo", -4f), new City(18.47f, -66.11f, "America/Puerto_Rico", -4f),
            // South America
            new City(4.71f, -74.07f, "America/Bogota", -5f), new City(-0.18f, -78.47f, "America/Guayaquil", -5f),
            new City(-12.05f, -77.04f, "America/Lima", -5f), new City(-13.53f, -71.97f, "America/Lima", -5f),
            new City(10.48f, -66.90f, "America/Caracas", -4f), new City(-16.50f, -68.15f, "America/La_Paz", -4f),
            new City(-33.45f, -70.67f, "America/Santiago", -4f),
            new City(-34.60f, -58.38f, "America/Argentina/Buenos_Aires", -3f),
            new City(-32.89f, -68.84f, "America/Argentina/Mendoza", -3f),
            new City(-34.90f, -56.16f, "America/Montevideo", -3f), new City(-25.26f, -57.58f, "America/Asuncion", -3f),
            new City(-23.55f, -46.63f, "America/Sao_Paulo", -3f), new City(-22.91f, -43.17f, "America/Sao_Paulo", -3f),
            new City(-15.79f, -47.88f, "America/Sao_Paulo", -3f), new City(-12.97f, -38.50f, "America/Bahia", -3f),
            new City(-8.05f, -34.88f, "America/Recife", -3f), new City(-3.12f, -60.02f, "America/Manaus", -4f),
            // Oceania
            new City(-33.87f, 151.21f, "Australia/Sydney", 10f), new City(-37.81f, 144.96f, "Australia/Melbourne", 10f),
            new City(-27.47f, 153.03f, "Australia/Brisbane", 10f), new City(-16.92f, 145.77f, "Australia/Brisbane", 10f),
            new City(-34.93f, 138.60f, "Australia/Adelaide", 9.5f), new City(-12.46f, 130.84f, "Australia/Darwin", 9.5f),
            new City(-23.70f, 133.88f, "Australia/Darwin", 9.5f), new City(-31.95f, 115.86f, "Australia/Perth", 8f),
            new City(-42.88f, 147.33f, "Australia/Hobart", 10f), new City(-36.85f, 174.76f, "Pacific/Auckland", 12f),
            new City(-45.03f, 168.66f, "Pacific/Auckland", 12f), new City(-18.14f, 178.44f, "Pacific/Fiji", 12f),
            new City(-9.44f, 147.18f, "Pacific/Port_Moresby", 10f), new City(-17.54f, -149.57f, "Pacific/Tahiti", -10f),
            new City(13.44f, 144.79f, "Pacific/Guam", 10f),
        };

        public static Zone For(double latitude, double longitude)
        {
            double best = double.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < Cities.Length; i++)
            {
                double d = DistanceKm(latitude, longitude, Cities[i].lat, Cities[i].lon);
                if (d < best) { best = d; bestIndex = i; }
            }
            if (bestIndex >= 0 && best <= MaxCityDistanceKm)
                return new Zone { id = Cities[bestIndex].id, utcOffset = Cities[bestIndex].offset, estimated = false };
            return new Zone { id = "", utcOffset = (float)Math.Round(longitude / 15.0), estimated = true };
        }

        static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0, D = Math.PI / 180.0;
            double dLat = (lat2 - lat1) * D, dLon = (lon2 - lon1) * D;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * D) * Math.Cos(lat2 * D) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * R * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
        }
    }
}
