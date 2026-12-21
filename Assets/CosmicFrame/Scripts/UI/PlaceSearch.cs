using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CesiumForUnity;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// Free-text place search. The text is typed on the headset's system keyboard (which also offers
    /// voice dictation), sent to Google's Places search with the Google Maps key (or, while no key is set,
    /// to the Cesium ion geocoder with the project's ion token), and the matches are listed for the user
    /// to pick. Picking one moves the map there.
    /// </summary>
    public class PlaceSearch : MonoBehaviour
    {
        public struct Result
        {
            public string label;       // full name from the geocoder
            public double latitude, longitude;
        }

        public PlanState plan;
        public AlignmentController alignment;
        [Tooltip("Google Maps key. When it is set, the search goes to Google's Places API directly.")]
        public MapKeys keys;
        public Cesium3DTileset tileset;      // source of the ion token and server, used while there is no Google key
        [Tooltip("The panels are hidden while the system keyboard is open, so none of them sits in front of it.")]
        public PanelLayout layout;
        [Tooltip("Which geocoder Cesium ion should use. The map is Google 3D Tiles, so Google is the matching one. Empty = ion default.")]
        public string geocoder = "google";

        [Header("Search field")]
        public Button searchButton;
        public TMP_Text queryLabel;
        public Button clearButton;
        public string prompt = "Search any place";
        [Tooltip("The search field's chosen look, shown while the keyboard is open.")]
        public GameObject typingMark;

        [Header("Typing bar: what is being typed, shown above the system keyboard")]
        [Tooltip("The panels hide while the keyboard is open, so the text being typed is shown on this bar in front of the user.")]
        public GameObject typingBar;
        public TMP_Text typingText;
        [Tooltip("How far in front of the eyes, and how far above eye level, the bar is put when the keyboard opens (metres).")]
        public float typingBarDistance = 0.85f, typingBarRise = 0.02f;

        [Header("Lists")]
        public GameObject presetsGroup;      // the landmark buttons, shown while there is no search
        public GameObject resultsGroup;
        public Button[] resultButtons;
        public TMP_Text[] resultLabels;
        public TMP_Text statusLabel;
        public TMP_Text attributionLabel;
        public Color normalInk = Color.white, chosenInk = Color.cyan, promptInk = Color.gray;

        public IReadOnlyList<Result> Results => _results;
        public string Status { get; private set; } = "";
        public bool Busy { get; private set; }

        readonly List<Result> _results = new List<Result>();
        TouchScreenKeyboard _keyboard;
        bool _keyboardWasActive;
        float _keyboardOpenedAt;
        bool _panelsBackEarly;
        string _query = "";
        int _chosen = -1;
        Coroutine _running;
        UnityWebRequest _request;    // the request in flight, so an interrupted search can be aborted and freed
        string _resumeQuery;         // a search cut short by the panel hiding; run again when it shows

        void Awake()
        {
            if (searchButton != null) searchButton.onClick.AddListener(OpenKeyboard);
            if (clearButton != null) clearButton.onClick.AddListener(Clear);
            for (int i = 0; i < resultButtons.Length; i++)
            {
                int index = i;
                resultButtons[i].onClick.AddListener(() => Choose(index));
            }
        }

        void OnEnable()
        {
            Render();
            // A search that the panel's hiding cut short (the menu or calendar took its spot) starts over.
            if (_resumeQuery != null)
            {
                string again = _resumeQuery;
                _resumeQuery = null;
                Search(again);
            }
        }

        void Update()
        {
            if (_keyboard == null) return;

            string typed = _keyboard.text ?? "";
            if (_keyboard.active) _keyboardWasActive = true;
            ShowTyped(typed);
            // What is being typed shows in the Place panel's own search field, with a blinking caret.
            if (queryLabel != null)
            {
                bool caret = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0;
                queryLabel.text = (typed.Length > 0 ? typed : "") + (caret ? "|" : "<color=#00000000>|</color>");
                queryLabel.color = normalInk;
            }

            // No sign of the keyboard after a while: bring the panels back, but keep listening. Some keyboards
            // never report themselves as active, and what was typed must not be lost.
            bool seen = _keyboardWasActive || TouchScreenKeyboard.visible || typed.Length > 0;
            if (!seen && !_panelsBackEarly && Time.unscaledTime - _keyboardOpenedAt > 6f)
            {
                _panelsBackEarly = true;
                if (layout != null) layout.SetVisible(true);
            }

            var status = _keyboard.status;
            bool closed = status == TouchScreenKeyboard.Status.LostFocus || (_keyboardWasActive && !_keyboard.active);
            if (status == TouchScreenKeyboard.Status.Done) FinishTyping(typed, true);
            else if (status == TouchScreenKeyboard.Status.Canceled) FinishTyping(typed, false);
            else if (closed) FinishTyping(typed, typed.Trim().Length > 0 && typed.Trim() != _query);
        }

        void OpenKeyboard()
        {
            Sfx.Play(SfxId.Tap);
            if (!TouchScreenKeyboard.isSupported)
            {
                Status = "Typing needs the headset keyboard";
                ShowResultsArea();
                Render();
                return;
            }
            _keyboardWasActive = false;
            _keyboardOpenedAt = Time.unscaledTime;
            _panelsBackEarly = false;
            Ui.Show(typingMark, true);
            // Always a fresh, empty field: the last search stays in the Place panel, not in the keyboard.
            TouchScreenKeyboard.hideInput = false;
            _keyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.Default, false, false, false, false, prompt);
            if (typingBar != null) { PlaceTypingBar(); ShowTyped(""); }
        }

        /// <summary>Puts the typing bar in front of the user, a little above eye level, where the keyboard does not cover it.</summary>
        void PlaceTypingBar()
        {
            if (typingBar == null) return;
            Camera cam = Camera.main;
            if (cam != null)
            {
                Transform head = cam.transform;
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
                forward.Normalize();
                Vector3 at = head.position + forward * typingBarDistance + Vector3.up * typingBarRise;
                // uGUI is read from its -Z side, so +Z points away from the reader.
                typingBar.transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward, Vector3.up));
            }
            typingBar.SetActive(true);
        }

        /// <summary>Shows the text typed so far on the bar, with a blinking caret, or the prompt while it is empty.</summary>
        public void ShowTyped(string typed)
        {
            if (typingText == null) return;
            bool caret = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0;
            if (string.IsNullOrEmpty(typed))
            {
                typingText.text = prompt;
                typingText.color = promptInk;
            }
            else
            {
                // The caret keeps its width when it blinks off, so the text does not jump.
                typingText.text = typed + (caret ? "|" : "<color=#00000000>|</color>");
                typingText.color = normalInk;
            }
        }

        /// <summary>Shows the typing bar with some text, without a keyboard. For checks in the editor.</summary>
        public void PreviewTyping(string typed)
        {
            PlaceTypingBar();
            ShowTyped(typed);
        }

        void HideTypingBar()
        {
            Ui.Show(typingMark, false);
            if (typingBar != null && typingBar.activeSelf) typingBar.SetActive(false);
        }

        void OnDisable()
        {
            _keyboard = null;
            HideTypingBar();
            if (layout != null) layout.SetVisible(true);
            // Unity stops this object's coroutines when it is hidden, which would leave "Searching..." on screen
            // for good. Stop the search cleanly and remember it for when the panel shows again.
            if (_running != null)
            {
                StopSearch();
                _resumeQuery = _query;
                Status = "";
            }
        }

        /// <summary>Ends a search in flight: the coroutine and the web request it was waiting on.</summary>
        void StopSearch()
        {
            if (_running != null) { StopCoroutine(_running); _running = null; }
            if (_request != null)
            {
                _request.Abort();
                _request.Dispose();
                _request = null;
            }
            Busy = false;
        }

        void FinishTyping(string typed, bool search)
        {
            _keyboard = null;
            HideTypingBar();
            if (layout != null) layout.SetVisible(true);
            if (search && typed.Trim().Length > 0) Search(typed);
            else Render();
        }

        /// <summary>Looks the text up and lists the matches. Safe to call directly (used by editor tests).</summary>
        public void Search(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            _query = text;
            _resumeQuery = null;
            StopSearch();
            _running = StartCoroutine(Run(text));
        }

        /// <summary>Back to the landmark list.</summary>
        public void Clear()
        {
            Sfx.Play(SfxId.Tap);
            StopSearch();
            _resumeQuery = null;
            _keyboard = null;
            HideTypingBar();
            if (layout != null) layout.SetVisible(true);
            _query = "";
            _results.Clear();
            _chosen = -1;
            Status = "";
            if (attributionLabel != null) attributionLabel.text = "";
            if (presetsGroup != null) presetsGroup.SetActive(true);
            if (resultsGroup != null) resultsGroup.SetActive(false);
            Render();
        }

        IEnumerator Run(string text)
        {
            Busy = true;
            _results.Clear();
            _chosen = -1;
            Status = "Searching...";
            ShowResultsArea();
            Render();

            if (keys != null && keys.HasGoogle)
            {
                yield return RunGoogle(text);
                yield break;
            }

            var server = tileset != null && tileset.ionServer != null ? tileset.ionServer : CesiumIonServer.defaultServer;
            string token = tileset != null && !string.IsNullOrEmpty(tileset.ionAccessToken) ? tileset.ionAccessToken
                : server != null ? server.defaultIonAccessToken : "";
            if (server == null || string.IsNullOrEmpty(token))
            {
                Finish("Map key missing, search is unavailable");
                yield break;
            }

            // The token travels in a header, never in the address.
            string url = server.apiUrl.TrimEnd('/') + "/v1/geocode/search?text=" + UnityWebRequest.EscapeURL(text);
            if (!string.IsNullOrEmpty(geocoder)) url += "&geocoder=" + UnityWebRequest.EscapeURL(geocoder);
            using (var request = UnityWebRequest.Get(url))
            {
                _request = request;
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = 12;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    long code = request.responseCode;
                    Debug.LogWarning("[CF-Search] failed: HTTP " + code + " " + request.error);
                    Finish(code == 401 || code == 403 ? "This map key is not allowed to search places"
                        : code == 0 ? "No answer: check the internet connection"
                        : "Search failed (" + code + ")");
                    yield break;
                }

                try
                {
                    Parse(request.downloadHandler.text);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CF-Search] could not read the answer: " + e.Message);
                    Finish("Search answer could not be read");
                    yield break;
                }
            }
            Debug.Log("[CF-Search] \"" + text + "\": " + _results.Count + " result(s)");
            Finish(_results.Count == 0 ? "No place found for \"" + text + "\"" : "");
        }

        const string GooglePlacesUrl = "https://places.googleapis.com/v1/places:searchText";
        const string GooglePlacesFields = "places.displayName,places.formattedAddress,places.location,places.attributions";

        /// <summary>Google Places API (New), Text Search: place names and addresses to coordinates.</summary>
        IEnumerator RunGoogle(string text)
        {
            var body = new JObject { ["textQuery"] = text, ["pageSize"] = Mathf.Max(1, resultButtons.Length) };
            using (var request = UnityWebRequest.Post(GooglePlacesUrl, body.ToString(Newtonsoft.Json.Formatting.None), "application/json"))
            {
                _request = request;
                // The key travels in a header, never in the address.
                request.SetRequestHeader("X-Goog-Api-Key", keys.GoogleMapsKey);
                request.SetRequestHeader("X-Goog-FieldMask", GooglePlacesFields);
                request.timeout = 12;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    long code = request.responseCode;
                    Debug.LogWarning("[CF-Search] Google search failed: HTTP " + code + " " + request.error);
                    Finish(code == 400 || code == 401 || code == 403 ? "This map key is not allowed to search places"
                        : code == 429 ? "Search limit reached, try again later"
                        : code == 0 ? "No answer: check the internet connection"
                        : "Search failed (" + code + ")");
                    yield break;
                }

                try
                {
                    ParseGoogle(request.downloadHandler.text);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CF-Search] could not read the answer: " + e.Message);
                    Finish("Search answer could not be read");
                    yield break;
                }
            }
            Debug.Log("[CF-Search] Google \"" + text + "\": " + _results.Count + " result(s)");
            Finish(_results.Count == 0 ? "No place found for \"" + text + "\"" : "");
        }

        /// <summary>Reads Google's answer: places with a name, an address and a location.</summary>
        void ParseGoogle(string json)
        {
            var root = JObject.Parse(json);
            var providers = new List<string>();
            if (root["places"] is JArray places)
                foreach (var p in places)
                {
                    if (_results.Count >= resultButtons.Length) break;
                    var at = p["location"];
                    if (at?["latitude"] == null || at["longitude"] == null) continue;
                    string name = (string)p["displayName"]?["text"] ?? "";
                    string address = (string)p["formattedAddress"] ?? "";
                    string label = name.Length == 0 ? address
                        : address.Length == 0 ? name
                        : address.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? address
                        : name + ", " + address;
                    if (label.Length == 0) continue;
                    _results.Add(new Result { label = label, latitude = (double)at["latitude"], longitude = (double)at["longitude"] });

                    if (p["attributions"] is JArray credits)
                        foreach (var c in credits)
                        {
                            string provider = (string)c["provider"];
                            if (!string.IsNullOrEmpty(provider) && !providers.Contains(provider)) providers.Add(provider);
                        }
                }

            // Google's rule: its name stays next to the results, written exactly so, with any data providers after it.
            string credit = "Google Maps";
            if (providers.Count > 0) credit += "  " + string.Join(", ", providers);
            if (attributionLabel != null) attributionLabel.text = credit;
        }

        void Finish(string status)
        {
            Busy = false;
            _running = null;
            _request = null;   // the using block frees it
            Status = status;
            Render();
        }

        /// <summary>Reads the geocoder's GeoJSON answer: features with a label and a point (or a box).</summary>
        void Parse(string json)
        {
            var root = JObject.Parse(json);
            if (root["features"] is JArray features)
            {
                foreach (var f in features)
                {
                    if (_results.Count >= resultButtons.Length) break;
                    string label = (string)f["properties"]?["label"] ?? (string)f["properties"]?["name"];
                    if (string.IsNullOrEmpty(label)) continue;

                    double lon, lat;
                    if (f["geometry"]?["coordinates"] is JArray c && c.Count >= 2)
                    {
                        lon = (double)c[0]; lat = (double)c[1];
                    }
                    else if (f["bbox"] is JArray b && b.Count >= 4)
                    {
                        lon = ((double)b[0] + (double)b[2]) * 0.5; lat = ((double)b[1] + (double)b[3]) * 0.5;
                    }
                    else continue;
                    _results.Add(new Result { label = label, latitude = lat, longitude = lon });
                }
            }

            // Whoever supplied the answer must be credited next to it.
            string credit = "";
            if (root["attributions"] is JArray attributions)
                foreach (var a in attributions)
                {
                    string html = (string)a["html"];
                    if (string.IsNullOrEmpty(html)) continue;
                    string plain = Regex.Replace(html, "<[^>]+>", " ");
                    plain = Regex.Replace(plain, "\\s+", " ").Trim();
                    if (plain.Length > 0) credit += (credit.Length > 0 ? "  " : "") + plain;
                }
            if (attributionLabel != null) attributionLabel.text = credit;
        }

        void Choose(int index)
        {
            if (index < 0 || index >= _results.Count) return;
            Sfx.Play(SfxId.Select);
            Result r = _results[index];
            _chosen = index;
            if (alignment != null) alignment.ClearTarget();
            var zone = TimeZoneGuess.For(r.latitude, r.longitude);
            // A single match is what the user asked for, so keep their words; otherwise name the one they picked.
            string name = _results.Count == 1 ? _query : ShortName(r.label);
            plan.SetPlace(name, r.latitude, r.longitude, 0, zone.utcOffset, zone.id);
            Render();
        }

        /// <summary>"Shaniwar Wada, Pune, Maharashtra, India" becomes "Shaniwar Wada, Pune".</summary>
        static string ShortName(string label)
        {
            string[] parts = label.Split(',');
            if (parts.Length <= 2) return label.Trim();
            return parts[0].Trim() + ", " + parts[1].Trim();
        }

        void ShowResultsArea()
        {
            if (presetsGroup != null) presetsGroup.SetActive(false);
            if (resultsGroup != null) resultsGroup.SetActive(true);
        }

        void Render()
        {
            if (queryLabel != null && _keyboard == null)
            {
                queryLabel.text = _query.Length > 0 ? _query : prompt;
                queryLabel.color = _query.Length > 0 ? normalInk : promptInk;
            }
            bool searching = resultsGroup != null && resultsGroup.activeSelf;
            if (clearButton != null) clearButton.gameObject.SetActive(searching || _query.Length > 0);

            for (int i = 0; i < resultButtons.Length; i++)
            {
                bool on = i < _results.Count;
                resultButtons[i].gameObject.SetActive(on);
                if (!on || i >= resultLabels.Length) continue;
                resultLabels[i].text = _results[i].label;
                resultLabels[i].color = i == _chosen ? chosenInk : normalInk;
            }
            if (statusLabel != null)
            {
                statusLabel.text = Status;
                statusLabel.gameObject.SetActive(Status.Length > 0);
            }
        }
    }
}
