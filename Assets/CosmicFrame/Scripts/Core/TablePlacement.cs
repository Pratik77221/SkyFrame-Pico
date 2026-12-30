using System;
using TMPro;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Puts the map where the user wants it: rest both hands flat on the table for a moment and the
    /// disc appears between them, at table height, as wide as the hands are apart.
    /// </summary>
    [DefaultExecutionOrder(-1000)]   // hides the experience before anything in it wakes up
    public class TablePlacement : MonoBehaviour
    {
        [Tooltip("Everything that makes up the experience (map stage, panels). Hidden until the first hand placement.")]
        public GameObject[] spawnOnPlace;
        [Tooltip("The editor has no hands, so there the experience appears by itself after this many seconds.")]
        public float editorSpawnSeconds = 2f;

        /// <summary>False until the user has placed the map for the first time.</summary>
        public bool Spawned { get; private set; }

        public TabletopStage stage;
        public Hand handA, handB;
        [Tooltip("Floating instruction shown while placing.")]
        public TMP_Text hint;
        [Tooltip("Flat ring that grows between the hands while they are held still.")]
        public Transform ring;
        public float holdSeconds = 1.2f;
        [Tooltip("How far the palm joint sits above the surface the hand rests on, in metres.")]
        public float palmAboveTable = 0.02f;
        [Tooltip("Placement gives up after this long, so the prompt never stays in the way. The map keeps its current spot.")]
        public float giveUpSeconds = 30f;
        [Tooltip("Gives up sooner when no hands are seen at all (controllers in use, or running in the editor).")]
        public float noHandsSeconds = 8f;

        public bool Placing { get; private set; }
        public event Action Placed;

        float _held, _since, _noHands;
        Vector3 _anchor;

        void Awake()
        {
            if (spawnOnPlace == null) return;
            foreach (var go in spawnOnPlace) if (go != null) go.SetActive(false);
        }

        void Start() => Begin();

        void Spawn()
        {
            Spawned = true;
            if (spawnOnPlace == null) return;
            foreach (var go in spawnOnPlace) if (go != null) go.SetActive(true);
        }

        public void Begin()
        {
            Placing = true;
            _held = 0f;
            _since = 0f;
            _noHands = 0f;
            if (hint != null) hint.gameObject.SetActive(true);
            if (ring != null) ring.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!Placing) return;

            // Nobody is placing: step aside and leave the map where it already is.
            bool anyHand = (handA != null && handA.IsConnected) || (handB != null && handB.IsConnected);
            _since += Time.unscaledDeltaTime;
            _noHands = anyHand ? 0f : _noHands + Time.unscaledDeltaTime;
            if (!Spawned)
            {
                // Nobody is using hands (controllers, or an emulator without a webcam): put the map in front
                // of the user instead of waiting forever. Move map starts hand placement again at any time.
                if (!Application.isEditor && _noHands > noHandsSeconds)
                {
                    PlaceInFront();
                    return;
                }
                // The editor has no hands at all, so it moves on sooner.
                if (Application.isEditor && _noHands > editorSpawnSeconds)
                {
                    Spawn();
                    Cancel();
                    return;
                }
            }
            else if (_held <= 0f && (_since > giveUpSeconds || _noHands > noHandsSeconds))
            {
                Cancel();
                return;
            }

            Transform head = Camera.main != null ? Camera.main.transform : null;
            PlaceHint(head);

            if (!Palm(handA, out Vector3 pa, out float flatA) || !Palm(handB, out Vector3 pb, out float flatB))
            {
                Waiting(!anyHand && _noHands > 3f
                    ? "No hands seen. Rest both hands flat on the table,\nor wait and the map will open in front of you"
                    : "Rest both hands flat on the table\nto place the map there");
                return;
            }

            Vector3 mid = (pa + pb) * 0.5f;
            float spread = Vector2.Distance(new Vector2(pa.x, pa.z), new Vector2(pb.x, pb.z));
            bool flat = flatA > 0.75f && flatB > 0.75f;
            bool level = Mathf.Abs(pa.y - pb.y) < 0.06f;
            bool apart = spread > 0.2f && spread < 1.2f;
            bool belowHead = head == null || head.position.y - mid.y > 0.2f;
            if (!flat || !level || !apart || !belowHead)
            {
                Waiting("Lay both palms flat, side by side");
                return;
            }

            // The timer restarts whenever the hands drift, so a passing gesture never places the map.
            if (_held <= 0f || Vector3.Distance(mid, _anchor) > 0.03f)
            {
                _anchor = mid;
                _held = 0.0001f;
            }
            _held += Time.deltaTime;
            float t = Mathf.Clamp01(_held / holdSeconds);

            if (hint != null) hint.text = "Hold still…";
            if (ring != null)
            {
                ring.gameObject.SetActive(true);
                ring.position = new Vector3(mid.x, mid.y - palmAboveTable + 0.002f, mid.z);
                ring.rotation = Quaternion.Euler(90f, 0f, 0f);
                ring.localScale = Vector3.one * Mathf.Lerp(0.08f, spread, t);
            }

            if (t >= 1f) Place(mid, spread, head);
        }

        /// <summary>
        /// Puts the map on an imagined table in front of the head, for when no hands are seen (also a test hook).
        /// </summary>
        public void PlaceInFront()
        {
            Transform head = Camera.main != null ? Camera.main.transform : null;
            Vector3 fwd = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 centre = head != null ? head.position + fwd * 0.85f + Vector3.down * 0.45f : stage.transform.position;
            stage.PlaceManually(centre, fwd, 0.9f);
            if (!Spawned) Spawn();
            Placing = false;
            if (hint != null) hint.gameObject.SetActive(false);
            if (ring != null) ring.gameObject.SetActive(false);
            Placed?.Invoke();
        }

        /// <summary>Stops placement without moving the map.</summary>
        public void Cancel()
        {
            Placing = false;
            _held = 0f;
            if (hint != null) hint.gameObject.SetActive(false);
            if (ring != null) ring.gameObject.SetActive(false);
        }

        /// <summary>The Move map button: starts placement, or calls it off if it is already running.</summary>
        public void Toggle()
        {
            if (Placing) Cancel();
            else Begin();
        }

        void Waiting(string message)
        {
            _held = 0f;
            if (hint != null) hint.text = message;
            if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
        }

        void PlaceHint(Transform head)
        {
            if (hint == null || head == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) return;
            Vector3 target = head.position + fwd.normalized * 0.65f + Vector3.down * 0.12f;
            hint.transform.position = Vector3.Lerp(hint.transform.position, target, 1f - Mathf.Exp(-4f * Time.deltaTime));
            hint.transform.rotation = Quaternion.LookRotation(hint.transform.position - head.position, Vector3.up);
        }

        void Place(Vector3 mid, float spread, Transform head)
        {
            Vector3 centre = new Vector3(mid.x, mid.y - palmAboveTable, mid.z);
            Vector3 fwd = head != null ? Vector3.ProjectOnPlane(centre - head.position, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            float scale = Mathf.Clamp(spread / (2f * stage.discRadius), 0.5f, 1.1f);
            stage.PlaceManually(centre, fwd.normalized, scale);
            if (!Spawned) Spawn();

            Placing = false;
            if (hint != null) hint.gameObject.SetActive(false);
            if (ring != null) ring.gameObject.SetActive(false);
            Sfx.Play(SfxId.Select);
            Placed?.Invoke();
        }

        /// <summary>
        /// Palm position and how flat the hand lies (1 = palm exactly horizontal, facing up or down).
        /// Works from joint positions only, so it does not depend on which hand it is.
        /// </summary>
        static bool Palm(Hand hand, out Vector3 palm, out float flatness)
        {
            palm = default;
            flatness = 0f;
            if (hand == null || !hand.IsConnected || !hand.IsTrackedDataValid) return false;
            if (!hand.GetJointPose(HandJointId.HandWristRoot, out Pose wrist) ||
                !hand.GetJointPose(HandJointId.HandIndex1, out Pose index) ||
                !hand.GetJointPose(HandJointId.HandMiddle1, out Pose middle) ||
                !hand.GetJointPose(HandJointId.HandRing1, out Pose ring))
                return false;
            Vector3 n = Vector3.Cross(index.position - wrist.position, ring.position - wrist.position);
            if (n.sqrMagnitude < 1e-10f) return false;
            flatness = Mathf.Abs(n.normalized.y);
            palm = (wrist.position + middle.position) * 0.5f;
            return true;
        }
    }
}
