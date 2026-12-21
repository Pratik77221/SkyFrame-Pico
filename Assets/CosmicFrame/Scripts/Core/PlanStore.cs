using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>One saved shot: where, when, which body, the target, and the held spot if there was one.</summary>
    [Serializable]
    public class SavedPlan
    {
        public string placeName;
        public double latitude, longitude, groundHeightM;
        public float utcOffsetHours;
        public string timeZoneId;
        public float radiusM;
        public int year, month, day;
        public float minuteOfDay;
        public int body;
        public bool hasTarget;
        public Vector3 targetM;
        public bool held;
        public Vector3 heldStandM;
        public int lens;
        public long savedUtcTicks;

        /// <summary>Short name for a list row, for example "Empire State Building · Sun".</summary>
        public string Title
        {
            get
            {
                string place = string.IsNullOrEmpty(placeName) ? "Plan" : placeName;
                int comma = place.IndexOf(',');
                if (comma > 0) place = place.Substring(0, comma);
                return place.Trim() + " · " + (body == (int)SkyBody.Sun ? "Sun" : "Moon");
            }
        }

        /// <summary>Second line of a list row, for example "23 Nov 2026 · 12:40 · Held".</summary>
        public string Subtitle
        {
            get
            {
                int m = Mathf.Clamp(Mathf.FloorToInt(minuteOfDay), 0, 1439);
                var date = new DateTime(Mathf.Clamp(year, 1, 9999), Mathf.Clamp(month, 1, 12), Mathf.Clamp(day, 1, DateTime.DaysInMonth(Mathf.Clamp(year, 1, 9999), Mathf.Clamp(month, 1, 12))));
                return date.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + " · " + (m / 60).ToString("00") + ":" + (m % 60).ToString("00")
                    + (held ? " · Held" : "") + (hasTarget ? "" : " · No target");
            }
        }
    }

    /// <summary>
    /// Keeps the user's saved plans in a small file on the headset and puts one back when asked.
    /// A plan is restored in the order the app needs: date and place first, then the target once the
    /// map of that place stands at its level, then the held spot.
    /// </summary>
    public class PlanStore : MonoBehaviour
    {
        public PlanState plan;
        public AlignmentController alignment;
        public Viewfinder viewfinder;
        public MapTiles tiles;
        [Tooltip("The oldest plan is dropped when one more than this is saved.")]
        public int maxPlans = 30;
        [Tooltip("Seconds a deleted plan can still be brought back.")]
        public float undoSeconds = 5f;

        [Serializable]
        class PlanFile
        {
            public int version = 1;
            public List<SavedPlan> plans = new List<SavedPlan>();
        }

        readonly List<SavedPlan> _plans = new List<SavedPlan>();
        SavedPlan _deleted;
        int _deletedIndex;
        float _deletedAt = -100f;
        int _loadToken;

        /// <summary>Newest first.</summary>
        public IReadOnlyList<SavedPlan> Plans => _plans;
        public bool Loading { get; private set; }
        /// <summary>Title of the plan that Undo would bring back.</summary>
        public string DeletedTitle => _deleted != null ? _deleted.Title : null;
        public bool UndoAvailable => _deleted != null && Time.unscaledTime - _deletedAt < undoSeconds;
        public event Action Changed;

        string FilePath => Path.Combine(Application.persistentDataPath, "plans.json");

        void Awake() => Read();

        void Update()
        {
            // The offer to undo runs out by itself.
            if (_deleted != null && Time.unscaledTime - _deletedAt >= undoSeconds)
            {
                _deleted = null;
                Changed?.Invoke();
            }
        }

        // ------------------------------------------------------------ save

        SavedPlan Capture()
        {
            var p = new SavedPlan
            {
                placeName = plan.placeName, latitude = plan.latitude, longitude = plan.longitude, groundHeightM = plan.groundHeightM,
                utcOffsetHours = plan.utcOffsetHours, timeZoneId = plan.timeZoneId, radiusM = plan.radiusM,
                year = plan.year, month = plan.month, day = plan.day, minuteOfDay = plan.minuteOfDay,
                body = (int)alignment.body, hasTarget = alignment.HasTarget, targetM = alignment.HasTarget ? alignment.TargetM : Vector3.zero,
                held = alignment.SpotHeld, heldStandM = alignment.SpotHeld ? alignment.HeldStandM : Vector3.zero,
                lens = viewfinder != null ? viewfinder.lens : 2,
                savedUtcTicks = DateTime.UtcNow.Ticks,
            };
            return p;
        }

        /// <summary>Two plans are the same shot when a photographer could not tell them apart.</summary>
        static bool Same(SavedPlan a, SavedPlan b)
        {
            if (Math.Abs(a.latitude - b.latitude) > 1e-6 || Math.Abs(a.longitude - b.longitude) > 1e-6) return false;
            if (a.year != b.year || a.month != b.month || a.day != b.day || Mathf.Abs(a.minuteOfDay - b.minuteOfDay) > 0.25f) return false;
            if (a.body != b.body || a.hasTarget != b.hasTarget || a.held != b.held) return false;
            if (Mathf.Abs(a.radiusM - b.radiusM) > 0.5f) return false;
            // Heights are compared above the ellipsoid, because the map's base level can settle after saving.
            Vector3 ta = a.targetM + Vector3.up * (float)a.groundHeightM, tb = b.targetM + Vector3.up * (float)b.groundHeightM;
            if (a.hasTarget && (ta - tb).sqrMagnitude > 1f) return false;
            Vector3 sa = a.heldStandM + Vector3.up * (float)a.groundHeightM, sb = b.heldStandM + Vector3.up * (float)b.groundHeightM;
            if (a.held && (sa - sb).sqrMagnitude > 1f) return false;
            return true;
        }

        /// <summary>True when the plan on the table is already in the list, so saving again would only duplicate it.</summary>
        public bool CurrentIsSaved => CurrentIndex >= 0;

        /// <summary>Which saved plan is the one on the table right now, or -1.</summary>
        public int CurrentIndex
        {
            get
            {
                if (plan == null || alignment == null || _plans.Count == 0) return -1;
                SavedPlan now = Capture();
                for (int i = 0; i < _plans.Count; i++) if (Same(_plans[i], now)) return i;
                return -1;
            }
        }

        public bool SaveCurrent()
        {
            if (plan == null || alignment == null || CurrentIsSaved) return false;
            _plans.Insert(0, Capture());
            while (_plans.Count > Mathf.Max(1, maxPlans)) _plans.RemoveAt(_plans.Count - 1);
            _deleted = null;
            Write();
            Changed?.Invoke();
            return true;
        }

        // ------------------------------------------------------------ delete and undo

        public void Delete(int index)
        {
            if (index < 0 || index >= _plans.Count) return;
            _deleted = _plans[index];
            _deletedIndex = index;
            _deletedAt = Time.unscaledTime;
            _plans.RemoveAt(index);
            Write();
            Changed?.Invoke();
        }

        public void Undo()
        {
            if (!UndoAvailable) return;
            _plans.Insert(Mathf.Clamp(_deletedIndex, 0, _plans.Count), _deleted);
            _deleted = null;
            Write();
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ load

        public void Load(int index)
        {
            if (index < 0 || index >= _plans.Count || plan == null || alignment == null) return;
            StopAllCoroutines();
            StartCoroutine(Apply(_plans[index], ++_loadToken));
        }

        IEnumerator Apply(SavedPlan p, int token)
        {
            Loading = true;
            Changed?.Invoke();

            alignment.ClearTarget();
            plan.year = p.year; plan.month = p.month; plan.day = p.day;
            plan.minuteOfDay = Mathf.Clamp(p.minuteOfDay, 0f, 1439.99f);
            plan.radiusM = Mathf.Clamp(p.radiusM, 200f, 3000f);
            plan.SetPlace(p.placeName, p.latitude, p.longitude, p.groundHeightM, p.utcOffsetHours, p.timeZoneId);
            alignment.SetBody((SkyBody)Mathf.Clamp(p.body, 0, 1));
            if (viewfinder != null) viewfinder.SetLens(p.lens);

            if (p.hasTarget)
            {
                // The target goes back once the map of that place stands at its measured level, so it lands on
                // the same real point and never floats over an empty disc.
                float waited = 0f;
                while (tiles != null && tiles.isActiveAndEnabled && !tiles.BaseKnown && waited < 12f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                bool stillThisPlan = token == _loadToken && !alignment.HasTarget
                    && Math.Abs(plan.latitude - p.latitude) < 1e-7 && Math.Abs(plan.longitude - p.longitude) < 1e-7;
                if (stillThisPlan)
                {
                    Vector3 lift = Vector3.up * (float)(p.groundHeightM - plan.groundHeightM);
                    alignment.SetTargetMetres(p.targetM + lift);
                    if (p.held) alignment.RestoreHeld(p.heldStandM + lift);
                }
            }

            if (token == _loadToken)
            {
                Loading = false;
                Changed?.Invoke();
            }
        }

        // ------------------------------------------------------------ file

        void Read()
        {
            _plans.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                var file = JsonUtility.FromJson<PlanFile>(File.ReadAllText(FilePath));
                if (file != null && file.plans != null) _plans.AddRange(file.plans);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CosmicFrame] Saved plans could not be read: " + e.Message);
            }
        }

        void Write()
        {
            try
            {
                var file = new PlanFile();
                file.plans.AddRange(_plans);
                // Written beside the real file first, so a crash mid-write never leaves half a list.
                string temp = FilePath + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(file));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(temp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CosmicFrame] Saved plans could not be written: " + e.Message);
            }
        }
    }
}
