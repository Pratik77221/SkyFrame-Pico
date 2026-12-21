using CesiumForUnity;
using UnityEngine;
using UnityEngine.Networking;

namespace CosmicFrame
{
    /// <summary>
    /// Chooses where the 3D map comes from. With a Google Maps key the tiles are requested from Google's
    /// Map Tiles API directly; without one the tileset keeps the Cesium ion source it was built with.
    /// The key is put into the address only while the app runs, so it is never saved into the scene.
    /// </summary>
    [DefaultExecutionOrder(-500)]   // before the tileset starts loading
    public class MapSource : MonoBehaviour
    {
        public const string GoogleRoot = "https://tile.googleapis.com/v1/3dtiles/root.json";

        public MapKeys keys;
        public Cesium3DTileset tileset;

        /// <summary>True when the map is loaded from Google directly.</summary>
        public bool Direct { get; private set; }

        void Awake() => Apply();

        public void Apply()
        {
            Direct = false;
            if (!Application.isPlaying || tileset == null || keys == null || !keys.HasGoogle) return;
            string url = GoogleRoot + "?key=" + UnityWebRequest.EscapeURL(keys.GoogleMapsKey);
            if (tileset.tilesetSource != CesiumDataSource.FromUrl) tileset.tilesetSource = CesiumDataSource.FromUrl;
            if (tileset.url != url) tileset.url = url;
            Direct = true;
            Debug.Log("[CF-Map] source: Google Map Tiles API (direct)");
        }
    }
}
