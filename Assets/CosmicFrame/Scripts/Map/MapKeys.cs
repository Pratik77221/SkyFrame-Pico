using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// The one place a map key is kept. The owner pastes the key here in the Inspector; nothing else in
    /// the project stores it.
    /// </summary>
    [CreateAssetMenu(menuName = "CosmicFrame/Map Keys", fileName = "MapKeys")]
    public class MapKeys : ScriptableObject
    {
        [Tooltip("Google Maps Platform API key with the Map Tiles API and the Places API (New) enabled. " +
                 "While this is empty the map and the place search keep going through Cesium ion.")]
        [SerializeField] string googleMapsKey = "";

        public string GoogleMapsKey => (googleMapsKey ?? "").Trim();

        /// <summary>True when the map and the search can go to Google directly.</summary>
        public bool HasGoogle => GoogleMapsKey.Length > 0;
    }
}
