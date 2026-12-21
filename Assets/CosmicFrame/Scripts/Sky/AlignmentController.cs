using System;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Holds the chosen target and body (sun or moon), keeps the answer up to date as time, date or
    /// place change, and draws it on the table: a marker on the target, a marker where to stand, and
    /// a beam from the standing spot through the target up to the body on the dome.
    /// </summary>
    public class AlignmentController : MonoBehaviour
    {
        public PlanState plan;
        public MapRoot map;
        public TabletopStage stage;
        public SkyDome dome;

        [Header("Visuals (children of the Stage, positions in stage metres)")]
        public Transform targetMarker;
        public Transform standMarker;
        [Tooltip("The standing figure's renderers: the solid ones, and the faint ones that show through buildings.")]
        public Renderer[] standSolid, standGhost;
        [Tooltip("Colour of the standing figure, and its colour when the shot does not work from that spot.")]
        public Color standInk = new Color(0.345f, 0.863f, 0.91f, 1f), standWarnInk = new Color(1f, 0.706f, 0.329f, 1f);
        [Range(0f, 1f)] public float ghostAlpha = 0.3f;
        public LineRenderer beam;
        [Tooltip("Shown at the far end of the beam while the spot is held: where the body has to be for the shot.")]
        public Transform alignPoint;

        public SkyBody body = SkyBody.Moon;

        public bool HasTarget { get; private set; }
        /// <summary>Target in map metres: x east, y up, z north of the map centre.</summary>
        public Vector3 TargetM { get; private set; }
        public AlignmentResult Result { get; private set; }
        /// <summary>True when the standing spot exists but lies beyond the edge of the disc.</summary>
        public bool StandOutsideDisc { get; private set; }
        /// <summary>Radius that would bring the standing spot onto the disc.</summary>
        public float NeededRadiusM { get; private set; }

        // ---- hold spot: the photographer stays put and the body moves ----

        /// <summary>True while the standing spot is frozen. Time then moves the sun or moon, not the spot.</summary>
        public bool SpotHeld { get; private set; }
        /// <summary>The frozen standing spot (ground point), in map metres.</summary>
        public Vector3 HeldStandM { get; private set; }
        /// <summary>While held: the angle right now between the body's centre and the target, seen from the spot.</summary>
        public float OffDeg { get; private set; }
        /// <summary>While held: the body's disc passes behind the target on this date.</summary>
        public bool HeldLinesUp { get; private set; }
        /// <summary>While held: the minute of this date at which the body is closest to the target.</summary>
        public float HeldBestMinute { get; private set; }
        /// <summary>While held: how close the body comes on this date, in degrees.</summary>
        public float HeldBestDeg { get; private set; }
        /// <summary>There is a time window to show: an alignment now, or a pass on this date for a held spot.</summary>
        public bool HasWindow => HasTarget && Result.Valid && (!SpotHeld || HeldLinesUp);

        int _heldKey = int.MinValue;
        float _heldStart, _heldEnd;
        // The map surface under the held spot as last read (NaN = not read yet). The spot only moves when
        // that surface itself moves; it is never snapped onto whatever the ray finds.
        float _heldGroundSeen = float.NaN;
        // Just after holding, the ground under the spot may still be loading. Until the user touches the time,
        // such a change places the spot again, exactly as if it had been held a moment later.
        bool _heldSettling;
        float _heldAtMinute;
        int _heldAtDay;

        /// <summary>The standing spot lies under a roof on the map: it falls inside a building.</summary>
        public bool StandUnderRoof { get; private set; }
        /// <summary>Something on the map stands between the standing spot and the target.</summary>
        public bool ViewBlocked { get; private set; }
        /// <summary>How far in front of the standing spot the view is blocked, in metres (0 inside a building).</summary>
        public float BlockedAtM { get; private set; }

        float _warmGround = float.NaN;   // where the last answer stood; the next search starts there

        public event Action Updated;
        public event Action TargetPicked;
        public event Action BecameValid;

        static readonly RaycastHit[] Hits = new RaycastHit[32];
        bool _wasValid;
        float _groundSeen, _nextRefine;

        /// <summary>Height of the target above the ground around its foot, in metres. Does not change with the map radius.</summary>
        public float TargetHeightAboveGroundM { get; private set; }

        /// <summary>
        /// The ground under the standing spot can change after the answer was worked out: the map's base
        /// level settles, or the tiles of that area arrive later. Look again once a second and redo the
        /// answer if it moved.
        /// </summary>
        void LateUpdate()
        {
            // The dome can still be settling on its size: keep the beam's far end on the body.
            if (HasTarget && Result.Valid && dome != null && beam != null && beam.gameObject.activeSelf && beam.positionCount == 3)
            {
                if (SpotHeld)
                {
                    // Held: the beam keeps its own direction and ends where it meets the sky, not on the body.
                    Vector3 along = beam.GetPosition(1) - beam.GetPosition(0);
                    if (along.sqrMagnitude > 1e-12f)
                    {
                        Vector3 endLocal = beam.transform.InverseTransformPoint(dome.WorldPointAlong(beam.transform.TransformDirection(along)));
                        beam.SetPosition(2, endLocal);
                        if (alignPoint != null) alignPoint.localPosition = endLocal;
                    }
                }
                else if (dome.TryBodyPosition(body, out Vector3 bodyWorld))
                    beam.SetPosition(2, beam.transform.InverseTransformPoint(bodyWorld));
            }
            if (!HasTarget || !Result.Valid || Time.unscaledTime < _nextRefine) return;
            _nextRefine = Time.unscaledTime + 1f;
            if (StreetLevel(Result.StandPointM, out float groundY, out _) && Mathf.Abs(groundY - _groundSeen) > 0.5f) Recompute();
        }

        /// <summary>Lowest ground in a ring around a point (streets rather than roofs), relative to the map base.</summary>
        float GroundAround(Vector3 pointM)
        {
            float lowest = float.MaxValue;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f, ring = i % 2 == 0 ? 35f : 80f;
                Vector3 p = new Vector3(pointM.x + Mathf.Cos(angle) * ring, 0f, pointM.z + Mathf.Sin(angle) * ring);
                if (TryGround(p, out float y, i == 0)) lowest = Mathf.Min(lowest, y);
            }
            return lowest < float.MaxValue ? lowest : 0f;
        }

        void OnEnable()
        {
            if (plan != null)
            {
                plan.GroundShifted += OnGroundShifted;
                plan.Changed += Recompute;
            }
            Recompute();
        }

        void OnDisable()
        {
            if (plan != null)
            {
                plan.GroundShifted -= OnGroundShifted;
                plan.Changed -= Recompute;
            }
        }

        /// <summary>The map's base moved up or down: keep the target on the same real point.</summary>
        void OnGroundShifted(double deltaM)
        {
            if (HasTarget) TargetM = new Vector3(TargetM.x, TargetM.y - (float)deltaM, TargetM.z);
            if (SpotHeld)
            {
                HeldStandM = new Vector3(HeldStandM.x, HeldStandM.y - (float)deltaM, HeldStandM.z);
                if (!float.IsNaN(_heldGroundSeen)) _heldGroundSeen -= (float)deltaM;
            }
        }

        /// <summary>Freezes the standing spot where it is now. Needs an alignment to freeze.</summary>
        public void HoldSpot()
        {
            if (SpotHeld || !HasTarget || !Result.Valid) return;
            HeldStandM = Result.StandPointM;
            SpotHeld = true;
            _heldKey = int.MinValue;
            _heldGroundSeen = StreetLevel(HeldStandM, out float seen, out _) ? seen : float.NaN;
            _heldSettling = true;
            _heldAtMinute = plan.minuteOfDay;
            _heldAtDay = plan.DayKey;
            Recompute();
        }

        /// <summary>Lets the standing spot follow the time again.</summary>
        public void ReleaseSpot()
        {
            if (!SpotHeld) return;
            SpotHeld = false;
            Recompute();
        }

        public void ToggleHold()
        {
            if (SpotHeld) ReleaseSpot(); else HoldSpot();
        }

        /// <summary>Puts back a held spot from a saved plan. The target must be set first.</summary>
        public void RestoreHeld(Vector3 standM)
        {
            if (!HasTarget) return;
            HeldStandM = standM;
            SpotHeld = true;
            _heldKey = int.MinValue;
            _heldGroundSeen = StreetLevel(HeldStandM, out float seen, out _) ? seen : float.NaN;
            _heldSettling = false;   // a saved spot goes back exactly where it was
            Recompute();
        }

        /// <summary>
        /// The standing spot for the current time. The spot depends on the height of the ground it stands on,
        /// and that height depends on where the spot is, so the two are settled together: start from where the
        /// last answer stood, move the spot, read the street level there, and repeat until they agree.
        /// </summary>
        AlignmentResult SolveOnGround(out float groundY)
        {
            // The same question as last time, and the map under the answer has not changed: the same answer.
            int key = HashCode.Combine(plan.DayKey, plan.minuteOfDay, (int)body, TargetM, plan.latitude, plan.longitude);
            if (_hasSolved && key == _solvedKey && StreetLevel(_solved.StandPointM, out float still, out _) && Mathf.Abs(still - _solvedStreet) < 0.3f)
            {
                groundY = _solvedGround;
                return _solved;
            }
            _hasSolved = false;

            groundY = float.IsNaN(_warmGround) ? 0f : _warmGround;
            AlignmentResult r = AlignmentSolver.Solve(plan, body, TargetM, plan.minuteOfDay, groundY);
            if (!r.Valid && groundY != 0f)
            {
                groundY = 0f;
                r = AlignmentSolver.Solve(plan, body, TargetM, plan.minuteOfDay, groundY);
            }
            if (!r.Valid) return r;

            // sunkY: a height at which the street under the spot is higher (the figure would be sunk in it).
            // airY: a height at which the street is lower (the figure would stand in the air).
            float sunkY = float.NaN, airY = float.NaN;
            AlignmentResult sunk = default;
            if (!Walk(ref r, ref groundY, 6, ref sunkY, ref airY, ref sunk) && !float.IsNaN(sunkY) && !float.IsNaN(airY))
            {
                // The street level jumps somewhere between the two heights: the edge of a building. Close in on
                // the jump and stand on its low side, where the figure is on or inside something, never in the air.
                for (int i = 0; i < 10 && Mathf.Abs(airY - sunkY) > 0.1f; i++)
                {
                    float mid = (sunkY + airY) * 0.5f;
                    AlignmentResult m = AlignmentSolver.Solve(plan, body, TargetM, plan.minuteOfDay, mid);
                    if (!m.Valid || !StreetLevel(m.StandPointM, out float street, out _)) break;
                    float gap = street - mid;
                    if (gap < -0.3f) airY = mid;
                    else
                    {
                        sunkY = mid;
                        sunk = m;
                        if (gap < 0.3f) break;   // they agree here after all
                    }
                }
                groundY = sunkY;
                r = sunk;

                // From the edge, one more walk: there is often level ground right beside it.
                AlignmentResult beside = r;
                float besideY = groundY, a = float.NaN, b = float.NaN;
                AlignmentResult unused = default;
                if (Walk(ref beside, ref besideY, 4, ref a, ref b, ref unused))
                {
                    r = beside;
                    groundY = besideY;
                }
            }
            _warmGround = groundY;
            _solved = r;
            _solvedGround = groundY;
            _solvedKey = key;
            _hasSolved = StreetLevel(r.StandPointM, out _solvedStreet, out _);
            return r;
        }

        bool _hasSolved;
        int _solvedKey;
        AlignmentResult _solved;
        float _solvedGround, _solvedStreet;

        /// <summary>
        /// Moves the spot to the street level under it, a few times over. True when the two agree. Along the way
        /// it notes a height at which the figure would be sunk and one at which it would be in the air.
        /// </summary>
        bool Walk(ref AlignmentResult r, ref float groundY, int steps, ref float sunkY, ref float airY, ref AlignmentResult sunk)
        {
            for (int i = 0; i <= steps; i++)
            {
                if (!StreetLevel(r.StandPointM, out float street, out _)) return true;   // no map there: nothing to settle against
                float gap = street - groundY;
                if (Mathf.Abs(gap) < 0.3f) return true;
                if (gap > 0f) { sunkY = groundY; sunk = r; }
                else airY = groundY;
                if (i == steps) break;
                AlignmentResult moved = AlignmentSolver.Solve(plan, body, TargetM, plan.minuteOfDay, street);
                if (!moved.Valid) return true;
                groundY = street;
                r = moved;
            }
            return false;
        }

        // The ground around a spot is read on these rings (metres), nearest first.
        static readonly float[] StreetRings = { 20f, 45f, 100f };
        const int StreetSamples = 6;
        /// <summary>A roof stands at least this far above the street beside it, on top of what a steep street could rise over the same distance.</summary>
        public const float RoofStepM = 6f;
        const float SteepStreet = 0.12f;

        /// <summary>
        /// Street level at a map position: the surface there, unless that surface is a roof, in which case the
        /// ground beside the building. A photographer stands in the street, so the standing spot never takes the
        /// height of a rooftop that happens to be under it.
        /// </summary>
        /// <param name="surfaceY">The map surface right at the position (the roof, when there is one).</param>
        bool StreetLevel(Vector3 pointM, out float y, out float surfaceY)
        {
            bool here = TryGround(pointM, out surfaceY);
            y = surfaceY;
            float lowest = float.MaxValue;
            for (int ring = 0; ring < StreetRings.Length; ring++)
            {
                float radius = StreetRings[ring], low = float.MaxValue;
                for (int i = 0; i < StreetSamples; i++)
                {
                    float angle = (i + ring * 0.5f) * Mathf.PI * 2f / StreetSamples;   // each ring turned a little, to look in more directions
                    Vector3 at = new Vector3(pointM.x + Mathf.Cos(angle) * radius, 0f, pointM.z + Mathf.Sin(angle) * radius);
                    if (TryGround(at, out float g, false) && g < low) low = g;
                }
                if (low == float.MaxValue) continue;
                if (low < lowest) lowest = low;
                // The nearest ring that shows a clear drop is the street right beside the building.
                if (here && surfaceY - low > RoofStepM + SteepStreet * radius)
                {
                    y = low;
                    return true;
                }
            }
            if (here) return true;
            y = lowest;
            return lowest < float.MaxValue;
        }

        /// <summary>
        /// Looks from the standing eye towards the target for anything in the way. The last few metres before
        /// the target do not count: that is the target itself. A spot under a roof counts as blocked at once.
        /// </summary>
        void CheckView(AlignmentResult r)
        {
            StandUnderRoof = false;
            ViewBlocked = false;
            BlockedAtM = 0f;
            if (!r.Valid || StandOutsideDisc) return;   // beyond the map there is nothing to judge by

            if (TryGround(r.StandPointM, out float surface) && surface > r.StandPointM.y + 3f)
            {
                StandUnderRoof = true;
                ViewBlocked = true;
                return;
            }
            Transform mt = map.transform;
            float unit = mt.lossyScale.x;
            Vector3 eye = mt.TransformPoint(r.StandPointM + Vector3.up * AlignmentSolver.EyeHeightM);
            Vector3 line = mt.TransformPoint(TargetM) - eye;
            float length = line.magnitude;
            if (length < 1e-9f || unit < 1e-12f) return;
            float ownM = Mathf.Max(6f, length / unit * 0.03f);
            float reach = length - ownM * unit;
            if (reach <= 0f) return;
            int n = Physics.RaycastNonAlloc(eye, line / length, Hits, reach, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (Hits[i].distance < nearest && Hits[i].collider.transform.IsChildOf(mt)) nearest = Hits[i].distance;
            if (nearest == float.MaxValue) return;
            ViewBlocked = true;
            BlockedAtM = nearest / unit;
        }

        /// <summary>The answer for a frozen spot: where the body is now, and its pass on this date.</summary>
        AlignmentResult HeldResult()
        {
            var r = new AlignmentResult { Valid = true, StandPointM = HeldStandM };
            var p = AlignmentSolver.BodyAt(plan, body, plan.minuteOfDay);
            r.BodyAzimuthDeg = p.AzimuthDeg;
            r.BodyAltitudeDeg = p.AltitudeDeg;
            r.BodyDiameterDeg = p.AngularDiameterDeg;
            Vector3 d = TargetM - HeldStandM;
            r.DistanceM = new Vector2(d.x, d.z).magnitude;
            r.SuggestedFocalMm = 8f / (2f * Mathf.Tan((float)p.AngularDiameterDeg * Mathf.Deg2Rad * 0.5f));

            // The pass over the whole day only changes with the date, the place, the body, the target or the spot.
            int key = HashCode.Combine(plan.DayKey, (int)body, TargetM, HeldStandM);
            if (key != _heldKey)
            {
                _heldKey = key;
                HeldLinesUp = false;
                if (AlignmentSolver.ClosestApproach(plan, body, TargetM, HeldStandM, out float best, out float bestDeg))
                {
                    HeldBestMinute = best;
                    HeldBestDeg = bestDeg;
                    HeldLinesUp = bestDeg <= (float)p.AngularDiameterDeg * 0.5f && AlignmentSolver.BodyAt(plan, body, best).AltitudeDeg > 0.0;
                    if (HeldLinesUp) AlignmentSolver.Window(plan, body, TargetM, HeldStandM, best, out _heldStart, out _heldEnd);
                    else _heldStart = _heldEnd = best;
                }
                else
                {
                    HeldBestMinute = plan.minuteOfDay;
                    HeldBestDeg = 180f;
                    _heldStart = _heldEnd = plan.minuteOfDay;
                }
            }
            r.WindowStartMinute = _heldStart;
            r.WindowEndMinute = _heldEnd;
            OffDeg = AlignmentSolver.SeparationDeg(plan, body, TargetM, HeldStandM, plan.minuteOfDay);
            return r;
        }

        void Sightline(bool has, Vector3 targetLocal)
        {
            if (dome == null) return;
            Transform frame = beam != null ? beam.transform : stage.transform;
            dome.ShowSightline(has, body, frame.TransformPoint(targetLocal));
        }

        public void SetTargetWorld(Vector3 worldPoint)
        {
            SetTargetMetres(map.transform.InverseTransformPoint(worldPoint));
        }

        public void SetTargetMetres(Vector3 targetM)
        {
            TargetM = targetM;
            HasTarget = true;
            SpotHeld = false;   // a new target is a new shot
            TargetPicked?.Invoke();
            Recompute();
        }

        /// <summary>Raises or lowers the target point, for places where the map has no building shapes.</summary>
        /// <summary>How many times the aim point has been raised or lowered by hand this session.</summary>
        public int HeightNudges { get; private set; }

        public void NudgeTargetHeight(float deltaM)
        {
            if (!HasTarget) return;
            HeightNudges++;
            Vector3 t = TargetM;
            t.y = Mathf.Clamp(t.y + deltaM, -50f, 1000f);
            TargetM = t;
            Recompute();
        }

        public void ClearTarget()
        {
            HasTarget = false;
            SpotHeld = false;
            Recompute();
        }

        public void SetBody(SkyBody b)
        {
            if (body == b) return;
            body = b;
            _heldSettling = false;
            Recompute();
        }

        /// <summary>Widens the area on the disc so the standing spot comes into view.</summary>
        public void ExpandToFit()
        {
            if (StandOutsideDisc && plan != null) plan.SetRadius(NeededRadiusM);
        }

        public void Recompute()
        {
            if (plan == null || map == null || stage == null) return;
            float s = map.MetresToStage;

            if (!HasTarget)
            {
                Result = default;
                StandOutsideDisc = false;
                StandUnderRoof = false;
                ViewBlocked = false;
                BlockedAtM = 0f;
                _wasValid = false;
                SpotHeld = false;
                OffDeg = 0f;
                Show(false, false, false);
                Sightline(false, default);
                Updated?.Invoke();
                return;
            }

            float groundY = 0f;
            AlignmentResult r;
            if (SpotHeld)
            {
                // The spot stays where it is. It follows the ground only by as much as the map under it has moved
                // since it was last read (tiles refining), never by the gap the solver may have left to that surface.
                if (_heldSettling && (Mathf.Abs(plan.minuteOfDay - _heldAtMinute) > 0.001f || plan.DayKey != _heldAtDay)) _heldSettling = false;
                if (StreetLevel(HeldStandM, out float heldGround, out _))
                {
                    if (float.IsNaN(_heldGroundSeen)) _heldGroundSeen = heldGround;
                    else if (Mathf.Abs(heldGround - _heldGroundSeen) > 0.5f)
                    {
                        AlignmentResult again = _heldSettling ? SolveOnGround(out _) : default;
                        if (again.Valid)
                        {
                            HeldStandM = again.StandPointM;
                            _heldGroundSeen = StreetLevel(HeldStandM, out float settled, out _) ? settled : float.NaN;
                        }
                        else
                        {
                            HeldStandM = new Vector3(HeldStandM.x, HeldStandM.y + (heldGround - _heldGroundSeen), HeldStandM.z);
                            _heldGroundSeen = heldGround;
                        }
                        _heldKey = int.MinValue;
                    }
                }
                groundY = HeldStandM.y;
                r = HeldResult();
            }
            else
            {
                OffDeg = 0f;
                r = SolveOnGround(out groundY);
            }
            Result = r;
            _groundSeen = r.Valid && StreetLevel(r.StandPointM, out float seenY, out _) ? seenY : groundY;
            TargetHeightAboveGroundM = TargetM.y - GroundAround(TargetM);

            Vector3 t = TargetM * s;
            if (targetMarker != null) targetMarker.localPosition = t;

            if (!r.Valid)
            {
                StandOutsideDisc = false;
                Show(true, false, false);
                Sightline(true, t);   // no alignment right now, but the sky stays where it was drawn
            }
            else
            {
                Vector3 eye = (r.StandPointM + Vector3.up * AlignmentSolver.EyeHeightM) * s;
                float discR = stage.discRadius;
                float standDistM = new Vector2(r.StandPointM.x, r.StandPointM.z).magnitude;
                StandOutsideDisc = standDistM * s > discR * 0.97f;
                NeededRadiusM = Mathf.Clamp(Mathf.Ceil(standDistM * 1.2f / 50f) * 50f, 200f, 3000f);   // a round number, to the next 50 m

                Vector3 dir = (t - eye).normalized;
                Vector3 start = eye;
                if (StandOutsideDisc)
                {
                    // Start the beam where the sight line crosses the rim on its way in.
                    float a = dir.x * dir.x + dir.z * dir.z;
                    float b = 2f * (eye.x * dir.x + eye.z * dir.z);
                    float c = eye.x * eye.x + eye.z * eye.z - discR * discR;
                    float d = b * b - 4f * a * c;
                    if (a > 1e-9f && d > 0f)
                    {
                        float u = (-b - Mathf.Sqrt(d)) / (2f * a);
                        if (u > 0f) start = eye + dir * u;
                    }
                }

                // Carry on past the target until the beam meets the dome, where the body sits.
                float domeR = dome != null ? dome.domeRadius : 0.42f;
                float td = Vector3.Dot(t, dir);
                float disc = td * td - t.sqrMagnitude + domeR * domeR;
                Vector3 end = disc > 0f && t.magnitude < domeR ? t + dir * (-td + Mathf.Sqrt(disc)) : t + dir * 0.2f;
                // The body's marker goes to that same point, so the beam visibly ends on the sun or moon.
                Sightline(true, t);
                if (dome != null && beam != null)
                {
                    if (SpotHeld) end = beam.transform.InverseTransformPoint(dome.WorldPointAlong(beam.transform.TransformDirection(dir)));
                    else if (dome.TryBodyPosition(body, out Vector3 bodyWorld)) end = beam.transform.InverseTransformPoint(bodyWorld);
                }
                if (alignPoint != null) alignPoint.localPosition = end;

                if (beam != null)
                {
                    beam.positionCount = 3;
                    beam.SetPosition(0, start);
                    beam.SetPosition(1, t);
                    beam.SetPosition(2, end);
                }
                if (standMarker != null) standMarker.localPosition = r.StandPointM * s;
                Show(true, !StandOutsideDisc, true);
            }

            CheckView(r);
            TintStand();
            if (r.Valid && !_wasValid) BecameValid?.Invoke();
            _wasValid = r.Valid;
            Updated?.Invoke();
        }

        static readonly int ColorId = Shader.PropertyToID("_Color");
        MaterialPropertyBlock _ink;
        int _inkState = -1;

        /// <summary>The figure turns amber when it is inside a building or a building blocks its view.</summary>
        void TintStand()
        {
            int state = ViewBlocked ? 1 : 0;
            if (state == _inkState) return;
            _inkState = state;
            _ink ??= new MaterialPropertyBlock();
            Color c = ViewBlocked ? standWarnInk : standInk;
            _ink.SetColor(ColorId, c);
            if (standSolid != null) foreach (Renderer r in standSolid) if (r != null) r.SetPropertyBlock(_ink);
            c.a *= ghostAlpha;
            _ink.SetColor(ColorId, c);
            if (standGhost != null) foreach (Renderer r in standGhost) if (r != null) r.SetPropertyBlock(_ink);
        }

        void Show(bool target, bool stand, bool beamOn)
        {
            bool point = beamOn && SpotHeld;
            if (alignPoint != null && alignPoint.gameObject.activeSelf != point) alignPoint.gameObject.SetActive(point);
            if (targetMarker != null && targetMarker.gameObject.activeSelf != target) targetMarker.gameObject.SetActive(target);
            if (standMarker != null && standMarker.gameObject.activeSelf != stand) standMarker.gameObject.SetActive(stand);
            if (beam != null && beam.gameObject.activeSelf != beamOn) beam.gameObject.SetActive(beamOn);
        }

        /// <summary>Ground (or roof) height under a map position, from the map's colliders.</summary>
        bool TryGround(Vector3 standM, out float groundY, bool sync = true)
        {
            groundY = 0f;
            if (sync) Physics.SyncTransforms();   // the map may have been rescaled or moved this very frame
            Transform mt = map.transform;
            float scale = mt.lossyScale.y;
            Vector3 origin = mt.TransformPoint(new Vector3(standM.x, 1500f, standM.z));
            int n = Physics.RaycastNonAlloc(origin, -mt.up, Hits, 2500f * scale, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance >= best || !h.collider.transform.IsChildOf(mt)) continue;
                best = h.distance;
                groundY = mt.InverseTransformPoint(h.point).y;
            }
            return best < float.MaxValue;
        }
    }
}
