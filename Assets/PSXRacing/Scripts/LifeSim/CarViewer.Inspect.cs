using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// INSPECT, THE REAL THING (pc149; owner 2026-12-30: "Now that engine models and modular drivetrain/suspension
    /// components are being added, I'd like to see them displayed when inspecting the car"). The turntable's rig, looked at
    /// from where a mechanic stands:
    ///
    ///   Bay      the hood open, over the engine bay (CarParts + CarEngineBay: the car's own opening hood)
    ///   Engine   the engine on its own, out of the car, for a car whose hood does not open yet; its cooling set where it
    ///            stands round it when that is what is being looked at
    ///   Under    from below, raised, the real running gear (InspectionGear; the LAB row "undercar" is not asked)
    ///   Wheels   side-on, with the hub, disc and caliper where a wheel is off
    ///   Body     the whole car
    ///
    /// The picked part is LIT: its own mesh a second time in plain amber, a millimetre and a half nearer the eye. The camera
    /// can be turned and zoomed by mouse, finger, pad and keys, and eases to the part that is picked. What one press needs is
    /// kept while the page is rebuilt round it (every press does), and let go three seconds after the picture is left.
    /// Loading is a step a frame: nothing here waits for a file. LAB row "inspectpicture".
    /// </summary>
    public partial class CarViewer
    {
        public enum InspectView { None, Bay, Engine, Under, Wheels, Body }

        /// <summary>The view that is up, None on every other page.</summary>
        public InspectView Inspecting => pose == ViewPose.Inspect ? view : InspectView.None;
        /// <summary>Everything asked for has been looked for: <see cref="LitCount"/> is final.</summary>
        public bool LitSettled => lit == null || lit.Length == 0 || litDone;
        /// <summary>How many pieces are lit.</summary>
        public int LitCount => glows.Count;
        /// <summary>A piece was asked for by its name (not only a place to look at, "+...").</summary>
        public bool LitAsked { get { if (lit != null) foreach (var n in lit) if (!n.StartsWith("+")) return true; return false; } }
        /// <summary>The tools: the lit pieces are drawn or not (the difference is what can be seen of them).</summary>
        public void LitShown(bool on) { foreach (var g in glows) if (g.r != null) g.r.enabled = on; }
        /// <summary>The tools: is the engine there, in the bay or on its own?</summary>
        public bool EngineUp { get { if (view == InspectView.Engine) return enginePieces.Count > 0; var b = view == InspectView.Bay ? CarEngineBay.Of(bodyFilter) : null; return b != null && b.Shown; } }
        /// <summary>The tools: where the eye stands (degrees round from the nose, degrees up).</summary>
        public Vector2 InspectFrom => new Vector2(eye.az, eye.up);
        /// <summary>The picture that is shown (the tools).</summary>
        public RenderTexture Target2 => Target;
        /// <summary>Tests: the camera eases (false: it is there at once, as in the picture tools).</summary>
        public static bool InspectEase = true;

        InspectView view;
        CarSpec inspectSpec;
        string inspectOf = "";       // car and view: another one starts from its own angle
        string[] lit;
        string litKey = "";
        bool litDone, inspectHeld, hoodOurs;
        int step;                    // Bay: 0 nothing asked, 1 the engine asked for, 2 the hood asked for
        float inspectAt, freeAt;

        // the eye: where it wants to be and where it is (degrees round from the nose, degrees up, metres, a point)
        struct Eye { public float az, up, back, lens; public Vector3 at; }
        Eye want, eye;
        float zoom = 1f, userAz, userUp;
        bool eyeSet;
        float upMin, upMax, azSpan;  // (azSpan 0: all the way round)

        static readonly Color Amber = new Color(1f, 0.60f, 0.10f, 1f);
        const float InspectFov = 30f, LongLens = 19f, NearClip = 0.05f, LitProud = 0.0015f;

        // ------------------------------------------------------------------
        //  What can be shown
        // ------------------------------------------------------------------

        /// <summary>Does this shell open its hood onto an engine?</summary>
        public static bool HasBay(CarModelDef def)
        {
            if (!CarParts.Allowed(def)) return false;
            var p = CarParts.PartsDef(def);
            return p != null && p.hasEngineMount && (CarParts.Available(def) & CarParts.Hood) != 0;
        }

        /// <summary>The inspection's picture of an owned car. <paramref name="names"/>: the pieces to light ("RG_Hub_*" = every
        /// piece whose name begins so). Then <see cref="AttachTo"/>, as with every view.</summary>
        public void ShowInspect(OwnedCar car, CarSpec spec, InspectView v, string[] names, bool wheelsAreOff, float aspect)
        {
            SetPose(ViewPose.Inspect, aspect);
            ShowOwned(car, spec);
            if (Shown == null) return;
            inspectHeld = true; freeAt = 0f;
            inspectSpec = spec;
            view = v;
            string of = (car != null ? car.id : spec.id) + "/" + Shown.key + "/" + v;
            bool other = of != inspectOf;
            inspectOf = of;
            string key = string.Join(",", names ?? new string[0]) + (wheelsAreOff ? "/off" : "");
            if (other || key != litKey)
            {
                litKey = key; lit = names; litDone = false;
                Unlight();
                userAz = userUp = 0f; zoom = 1f;      // (another part: from the angle it is seen best)
            }
            if (other) { eyeSet = false; step = 0; }

            // the hood: only in the bay's view; everything else sees the car shut (but the engine on its own: no car is in that
            // picture, and it is still open when he looks back)
            if (v != InspectView.Bay && v != InspectView.Engine && hoodOurs) ShutHood();
            if (v == InspectView.Bay && (CarParts.MaskOf(bodyFilter) & CarParts.Hood) != 0) step = 2;
            // the running gear: under the car, and behind a wheel that is off
            if (inspectionGear != null)
            {
                inspectionGear.ForPage = v == InspectView.Under || v == InspectView.Wheels;
                inspectionGear.Raise(v == InspectView.Under, 1f);
            }
            InspectHeld(v == InspectView.Under);   // (up on his stands or his lift: what holds it is in the picture, CarViewer.Raised.cs)
            SetWheelsOff(wheelsAreOff && (v == InspectView.Wheels || v == InspectView.Under));
            if (shadowR == null && shadow != null) shadowR = shadow.GetComponent<Renderer>();
            if (shadowR != null) shadowR.enabled = v != InspectView.Under;
            if (v == InspectView.Engine) MakeEngine(); else if (engineStand != null) engineStand.gameObject.SetActive(false);
            aimDue = true;
        }
        Renderer shadowR;
        bool aimDue;

        /// <summary>The page's own rebuild leaves this pose for a moment at every press; only what the next picture would show wrong
        /// is put back at once.</summary>
        void InspectPoseLeft()
        {
            cam.nearClipPlane = 0.3f;
            cam.fieldOfView = 34f;
            if (sun != null) sun.transform.rotation = Quaternion.Euler(26f, 38f, 0f);
            if (shadowR != null) shadowR.enabled = true;
            if (engineStand != null) engineStand.gameObject.SetActive(false);
            if (insideR != null) insideR.enabled = false;
            InspectHeld(false);
        }

        /// <summary>Another picture is about to be drawn: the car as every other page knows it.</summary>
        void InspectLetGo()
        {
            if (!inspectHeld) return;
            inspectHeld = false;
            Unlight();
            litKey = ""; lit = null; inspectOf = ""; view = InspectView.None; step = 0; eyeSet = false;
            if (hoodOurs) ShutHood();
            if (inspectionGear != null && inspectionGear.ForPage)
            {
                inspectionGear.ForPage = false;
                inspectionGear.Raise(false, 0f);
                if (wheelsOff) SetWheelsOff(true);      // (a car that stands without wheels: its plain hubs again)
            }
            freeAt = Time.unscaledTime + 3f;
        }

        void ShutHood()
        {
            hoodOurs = false;
            if (Shown != null && (CarParts.MaskOf(bodyFilter) & CarParts.Hood) != 0) CarParts.Set(bodyFilter, Shown, 0, instant: true);
        }

        /// <summary>From Update, on every page: the page is gone (or shows something else), then what it held goes too.</summary>
        void InspectUpdate()
        {
            if (inspectHeld && pose != ViewPose.Inspect) InspectLetGo();
            if (inspectHeld && !Visible) { InspectLetGo(); SetPose(ViewPose.Showroom); }
            if (freeAt > 0f && Time.unscaledTime >= freeAt) InspectFree();
        }

        void InspectFree()
        {
            freeAt = 0f;
            if (pose != ViewPose.Inspect || view != InspectView.Engine) DropEngine();
            if (glows.Count == 0) { foreach (var m in litMats.Values) Kill(m); litMats.Clear(); }
            if (insideR != null && !insideR.enabled) { Kill(insideR.gameObject); Kill(insideMat); insideR = null; insideF = null; insideMat = null; }
            if (wheelsOff) return;
            for (int i = 0; i < 4; i++) { if (brakeCorner[i] != null) Kill(brakeCorner[i].gameObject); brakeCorner[i] = null; }
            brakeSet = null;
        }

        void InspectDestroyed()
        {
            DropEngine();
            foreach (var m in litMats.Values) Kill(m);
            litMats.Clear();
            Kill(insideMat);
            foreach (var m in plainLooks.Values) if (m != null) { Kill(m.mainTexture); Kill(m); }
            plainLooks.Clear();
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------
        //  A step a frame
        // ------------------------------------------------------------------

        void InspectTick()
        {
            if (Shown == null || view == InspectView.None) return;
            bool playing = Application.isPlaying;
            float now = Time.unscaledTime, dt = Mathf.Clamp(now - inspectAt, 0f, 0.1f);
            inspectAt = now;
            ShellInside(view == InspectView.Under);
            if (view == InspectView.Bay)
            {
                if (step >= 2 && CarEngineBay.Of(bodyFilter) == null) step = 0;      // (the car was dressed anew: its bay goes in again)
                if (step == 0) { CarEngineBay.Preload(bodyFilter, Shown, inspectSpec); step = 1; if (!playing) step = 2; }
                else if (step == 1)
                {
                    var bay = CarEngineBay.Of(bodyFilter);
                    if (bay == null || bay.Ready) step = 2;
                }
                if (step == 2 && (CarParts.MaskOf(bodyFilter) & CarParts.Hood) == 0)
                {
                    hoodOurs = CarParts.Set(bodyFilter, Shown, CarParts.Hood, instant: !playing) != null;
                    step = 3;
                }
            }
            else if (view == InspectView.Engine && enginePieces.Count == 0) MakeEngine();
            else if (view == InspectView.Under && inspectionGear != null) inspectionGear.Refresh();

            for (int i = 0; i < glows.Count; i++)
                if (glows[i].t == null) { Unlight(); litDone = false; break; }   // (the bay was put together again)
            if (litDone && view == InspectView.Bay)
            {
                var now3 = CarEngineBay.Of(bodyFilter);
                if (now3 == null || now3.ShapeNo != litShape) { Unlight(); litDone = false; }      // (bent, or straight again, since)
            }
            if (!litDone && lit != null && lit.Length > 0 && Light()) { litDone = true; aimDue = true; }
            if (aimDue) { Aim(); aimDue = false; }

            float k = !playing || !InspectEase || !eyeSet ? 1f : 1f - Mathf.Exp(-dt * 9f);
            var goal = want;
            goal.az += userAz; goal.up = Mathf.Clamp(goal.up + userUp, upMin, upMax); goal.back *= zoom;
            eye.az = eyeSet ? Mathf.LerpAngle(eye.az, goal.az, k) : goal.az;
            eye.up = eyeSet ? Mathf.Lerp(eye.up, goal.up, k) : goal.up;
            eye.back = eyeSet ? Mathf.Lerp(eye.back, goal.back, k) : goal.back;
            eye.at = eyeSet ? Vector3.Lerp(eye.at, goal.at, k) : goal.at;
            eye.lens = eyeSet ? Mathf.Lerp(eye.lens, goal.lens, k) : goal.lens;
            eyeSet = true;
            PlaceInspect();
        }

        /// <summary>FROM BELOW the shell's far side is looked at from its inside, and the shell is one skin that has none: the wheels stood
        /// beside the car with the background between. Its inside faces, a second time, near-black.</summary>
        void ShellInside(bool on)
        {
            Mesh mesh = on && inspectionGear != null ? inspectionGear.OpenShell : null;
            if (mesh == null) { if (insideR != null) insideR.enabled = false; return; }
            if (insideR == null)
            {
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) return;
                insideMat = new Material(sh) { name = "InspectInside", hideFlags = HideFlags.DontSave, color = new Color(0.075f, 0.075f, 0.085f, 1f) };
                insideMat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Front);
                var go = new GameObject("InspectInside") { layer = bodyRoot.gameObject.layer };
                go.transform.SetParent(bodyFilter.transform, false);
                insideF = go.AddComponent<MeshFilter>();
                insideR = go.AddComponent<MeshRenderer>();
                insideR.sharedMaterial = insideMat;
                insideR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                insideR.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                insideR.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            insideR.renderingLayerMask = bodyRenderer.renderingLayerMask;
            if (insideF.sharedMesh != mesh) insideF.sharedMesh = mesh;
            insideR.enabled = true;
        }
        MeshFilter insideF; MeshRenderer insideR; Material insideMat;

        void PlaceInspect()
        {
            if (view == InspectView.None || !eyeSet) return;
            var t = cam.transform;
            float up = Mathf.Clamp(eye.up, -88f, 88f) * Mathf.Deg2Rad;
            Vector3 flat = Quaternion.AngleAxis(eye.az, Vector3.up) * Nose;
            t.position = eye.at + (flat * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up)) * eye.back;
            t.rotation = Quaternion.LookRotation(eye.at - t.position, Vector3.up);
            cam.orthographic = false;
            cam.fieldOfView = eye.lens;
            cam.nearClipPlane = NearClip;
            // the light he holds: from over the shoulder that looks, higher when he looks down
            if (sun != null)
            {
                Vector3 d = t.forward + t.right * 0.45f + (view == InspectView.Under ? Vector3.up * 0.15f : Vector3.down * 0.55f);
                sun.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            foreach (var g in glows)
            {
                if (g.t == null || g.t.parent == null) continue;
                Vector3 p = g.t.parent.TransformPoint(g.rest);
                Vector3 c = g.r != null ? g.r.bounds.center : p;
                g.t.position = p + (t.position - c).normalized * LitProud;
            }
        }

        /// <summary>Which way the car (and the engine on its own) points: the pinned views stand its nose to the right.</summary>
        static readonly Vector3 Nose = Vector3.right;

        // ------------------------------------------------------------------
        //  Where to look from
        // ------------------------------------------------------------------

        void Aim()
        {
            want.lens = InspectFov;
            float tan = Mathf.Tan(InspectFov * 0.5f * Mathf.Deg2Rad);
            float wide = tan * Mathf.Max(poseAspect, 1f);
            Vector3 floor = rig.position;
            bool any = GlowBox(out var box);
            azSpan = 0f;
            switch (view)
            {
                case InspectView.Bay:
                {
                    var hood = HoodBox(out float open);
                    // (from the front the open hood stands behind the bay: over its own angle it would stand in front of it)
                    upMin = 14f; upMax = Mathf.Clamp(open - 3f, 30f, 72f); azSpan = 82f;
                    want.up = Mathf.Min(50f, upMax - 4f); want.az = 14f;
                    want.at = hood.center + Vector3.down * 0.16f;
                    float s = Mathf.Sin(want.up * Mathf.Deg2Rad), c = Mathf.Cos(want.up * Mathf.Deg2Rad);
                    want.back = Mathf.Max((hood.size.x * s + 0.35f * c) * 0.55f / tan, hood.size.z * 0.60f / wide) + 0.25f;
                    if (any)
                    {
                        float side = Vector3.SignedAngle(Nose, Flat(box.center - want.at), Vector3.up);
                        want.az = Mathf.Abs(box.center.z - want.at.z) < 0.08f ? 8f : Mathf.Sign(side) * 24f;
                        bool pinned = SeenFrom.TryGetValue(shownKey + "/" + lit[0], out var pin);
                        if (pinned) { want.az = Mathf.Sign(side) * pin.x; want.up = pin.y; }
                        want.back = Near(box, tan, want.back * 0.74f, pinned ? 0.70f : 0.95f, out float t);
                        want.at = Vector3.Lerp(want.at, box.center, Mathf.Lerp(0.6f, 1f, t));
                    }
                    break;
                }
                case InspectView.Engine:
                {
                    upMin = -40f; upMax = 80f;
                    var e = EngineBox();
                    want.az = 58f; want.up = 24f; want.at = e.center;
                    float len = Mathf.Sqrt(e.size.x * e.size.x + e.size.z * e.size.z);
                    want.back = Mathf.Max(e.size.y * 0.62f / tan, len * 0.52f / wide) + len * 0.30f;
                    if (any)
                    {
                        Vector3 v = box.center - e.center;
                        Vector3 h = Flat(v);
                        // its own side of the engine, a little round to the default; from above or below as it lies
                        if (h.magnitude > 0.06f) want.az = Mathf.MoveTowardsAngle(Vector3.SignedAngle(Nose, h, Vector3.up), want.az, 28f);
                        want.up = v.y > 0.10f ? 34f : v.y < -0.10f ? -16f : 14f;
                        if (SeenFrom.TryGetValue(engineKeyUsed + "/" + lit[0], out var s)) { want.az = s.x; want.up = s.y; }
                        want.back = Near(box, tan, want.back * 0.82f, 0.75f, out float t);
                        want.at = Vector3.Lerp(e.center, box.center, Mathf.Lerp(0.5f, 1f, t));
                    }
                    break;
                }
                case InspectView.Under:
                {
                    upMin = -86f; upMax = -6f;
                    // Straight up from the pit, and from far away: the wheels hang down, and seen aslant or from near they stood beside the
                    // car with nothing round them.
                    want.az = 90f; want.up = -80f; want.at = floor + Vector3.up * 0.32f;
                    float full = Mathf.Max(carLength * 0.53f / wide, (carWidth * 0.86f + 0.5f) * 0.55f / tan) + 0.3f;
                    if (any && lit != null && System.Array.IndexOf(lit, "+corner") >= 0)
                    {
                        // one corner of the car, the front one on his side, from under its middle: the wheel stands behind it
                        var c = CornerBox();
                        var from = SeenFrom.TryGetValue(lit[0], out var s) ? s : CornerFrom;
                        want.at = c.center; want.az = from.x; want.up = from.y;
                        want.back = Mathf.Clamp(c.size.magnitude * 0.62f / tan, 1.0f, full * 0.7f);
                        break;
                    }
                    if (any)
                    {
                        want.at = Vector3.Lerp(want.at, box.center, 0.85f);
                        want.back = Mathf.Clamp(Mathf.Max(box.size.x * 0.7f / wide, (box.size.z * 0.86f + box.size.y) * 0.7f / tan) + 0.5f, full * 0.42f, full);
                        if (SeenFrom.TryGetValue(lit[0], out var s)) { want.az = s.x; want.up = s.y; break; }
                    }
                    else want.back = Mathf.Max(carLength * 0.53f / wide, carWidth * 0.58f / tan);
                    want.lens = LongLens;
                    want.back = want.back * tan / Mathf.Tan(LongLens * 0.5f * Mathf.Deg2Rad) + 0.4f;
                    break;
                }
                case InspectView.Wheels:
                {
                    upMin = 0f; upMax = 60f;
                    want.az = 90f; want.up = 3f;
                    want.at = floor + Vector3.up * Mathf.Max(0.55f, carHeight * 0.5f);
                    want.back = carWidth * 0.55f + Mathf.Max(carLength * 0.55f / wide, carHeight * 0.58f / tan);
                    if (lit != null && lit.Length > 0 && wheelFilters[1] != null)
                    {
                        // the front wheel on the side that faces him
                        want.at = wheelFilters[1].transform.position;
                        want.az = 70f; want.up = 9f; want.back = 1.9f;
                        // a spring or a strut stands over the hub, a disc is it
                        if (any) { var c = CornerBox(); want.at = Vector3.Lerp(want.at, c.center, 0.75f); want.back = Mathf.Clamp(c.size.magnitude * 0.62f / tan + 0.3f, 1.15f, 1.9f); }
                    }
                    break;
                }
                default:
                    upMin = 2f; upMax = 82f;
                    want.az = 38f; want.up = 15f;
                    want.at = floor + Vector3.up * carHeight * 0.25f;      // (low: the near corner of the nose stays in)
                    want.back = carLength * 0.37f + Mathf.Max(carLength * 0.5f / wide, carHeight * 0.74f / tan);
                    break;
            }
        }

        /// <summary>Where a piece is seen best, for the few that the rules below hide: "engine/piece" on the engine on its own, "shell/piece" under its hood, the piece alone
        /// from below (degrees round, degrees up; measured: InspectPictureShots.Parts and Play print the best place of each).</summary>
        static readonly Dictionary<string, Vector2> SeenFrom = new Dictionary<string, Vector2>
        {
            [EngineReal.I4FR + "/Eng_Head"] = new Vector2(150f, 10f),
            [EngineReal.I4FR + "/Eng_ThrottleBody"] = new Vector2(-60f, 10f),
            [EngineReal.I4FR + "/Eng_WaterPump"] = new Vector2(-30f, -22f),
            [EngineReal.I4FF + "/Eng_Head"] = new Vector2(0f, 10f),
            [EngineReal.I4FF + "/Eng_CamSensor"] = new Vector2(-150f, 40f),
            ["RG_StrutBody_*"] = new Vector2(0f, -30f), ["RG_Spring_*"] = new Vector2(0f, -30f),      // from the front, past the wheel
            ["Eng_Mounts"] = new Vector2(180f, -30f),                                                  // from behind, both of them
            ["civic_eg/Bay_Overflow"] = new Vector2(80f, 45f),                                         // over the fender: from the front the headlight hides it (degrees round on the part's own side)
        };

        /// <summary>A small part is looked at from nearer: it takes about half of the picture's height, as far as there is room for the eye
        /// (<paramref name="least"/>). <paramref name="t"/>: how much nearer, 0 to 1 (the picture's middle goes to the part with it).</summary>
        static float Near(Bounds b, float tan, float whole, float least, out float t)
        {
            float r = b.extents.magnitude, back = Mathf.Clamp(r / (0.5f * tan) + r * 0.4f, Mathf.Min(least, whole), whole);
            t = whole > least ? Mathf.InverseLerp(whole, least, back) : 0f;
            return back;
        }

        static readonly Vector2 CornerFrom = new Vector2(-60f, -30f);

        /// <summary>The lit pieces at one corner of the car: the foremost one on the side that is looked at.</summary>
        Bounds CornerBox()
        {
            Vector3 near = Quaternion.AngleAxis(90f, Vector3.up) * Nose; Bounds b = default; float best = float.MinValue;
            foreach (var g in glows)
            {
                if (g.r == null) continue;
                var c = g.r.bounds.center; float s = Vector3.Dot(c, Nose) + 0.5f * Vector3.Dot(c, near);
                if (s > best) { best = s; b = g.r.bounds; }
            }
            var first = b.center;
            foreach (var g in glows) if (g.r != null && Flat(g.r.bounds.center - first).magnitude < 0.45f) b.Encapsulate(g.r.bounds);
            return b;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The bay's opening, from the shut hood over it (world), and how far that hood opens.</summary>
        Bounds HoodBox(out float open)
        {
            open = 55f;
            var p = CarParts.PartsDef(Shown);
            var b = new Bounds(rig.position + Nose * carLength * 0.3f + Vector3.up * 0.8f, new Vector3(1f, 0.1f, 1.3f));
            if (p == null || p.openingParts == null) return b;
            foreach (var op in p.openingParts)
            {
                if (CarParts.BitOf(op.name) != CarParts.Hood || op.mesh == null) continue;
                open = Mathf.Abs(op.openDeg);
                var m = op.mesh.bounds; bool first = true;
                for (int i = 0; i < 8; i++)
                {
                    var c = bodyRoot.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
                    if (first) { b = new Bounds(c, Vector3.zero); first = false; } else b.Encapsulate(c);
                }
                break;
            }
            return b;
        }

        /// <summary>Turned and tilted by hand: degrees round the car, degrees up.</summary>
        public void InspectTurn(float round, float tilt)
        {
            if (pose != ViewPose.Inspect) return;
            userAz += round;
            if (azSpan > 0f) userAz = Mathf.Clamp(userAz, -azSpan - want.az, azSpan - want.az);
            userUp = Mathf.Clamp(want.up + userUp + tilt, upMin, upMax) - want.up;
        }

        /// <summary>Nearer under 1, further over 1.</summary>
        public void InspectZoom(float by)
        {
            if (pose != ViewPose.Inspect || float.IsNaN(by)) return;
            zoom = Mathf.Clamp(zoom * by, 0.34f, 1.30f);
        }

        /// <summary>The pad and the keys, a frame's worth: the right stick up and down tilts (its left and right turn, as every
        /// turntable's: <see cref="TurnInput"/>), the triggers zoom; ; and / tilt, - and = zoom.</summary>
        public void InspectKeys(float dt)
        {
            if (pose != ViewPose.Inspect) return;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            float tilt = 0f, near = 0f;
            if (pad != null)
            {
                float y = pad.rightStick.ReadValue().y;
                if (Mathf.Abs(y) > 0.15f) tilt += y;
                float t = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                if (Mathf.Abs(t) > 0.08f) near += t;
            }
            if (kb != null)
            {
                if (kb.semicolonKey.isPressed) tilt += 1f;
                if (kb.slashKey.isPressed) tilt -= 1f;
                if (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed) near += 1f;
                if (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed) near -= 1f;
            }
            if (tilt != 0f) InspectTurn(0f, tilt * 80f * dt);
            if (near != 0f) InspectZoom(Mathf.Exp(-near * 1.5f * dt));
        }

        // ------------------------------------------------------------------
        //  The part in the light
        // ------------------------------------------------------------------

        /// <summary><c>own</c>: a mesh made for this picture (a bent piece), put away with it.</summary>
        struct Glowing { public Transform t; public MeshRenderer r; public Vector3 rest; public Mesh own; }
        int litShape;
        readonly List<Glowing> glows = new List<Glowing>();
        readonly Dictionary<Material, Material> litMats = new Dictionary<Material, Material>();
        static Texture2D white;

        /// <summary>The part's own material with plain amber for a picture: its relief, its maps and the way it is drawn stay (the
        /// same shader, so it lies on the part to the hair).</summary>
        Material LitOf(Material m)
        {
            if (m == null) return null;
            if (litMats.TryGetValue(m, out var l) && l != null) return l;
            if (white == null)
            {
                white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "InspectWhite", hideFlags = HideFlags.DontSave };
                white.SetPixel(0, 0, Color.white); white.Apply(false);
            }
            l = new Material(m) { name = m.name + "_lit", hideFlags = HideFlags.DontSave, mainTexture = white };
            l.color = Amber;
            if (l.HasProperty("_Emission")) l.SetFloat("_Emission", 0.34f);
            PSXTexDecode.Stamp(l);
            litMats[m] = l;
            return l;
        }

        void Unlight()
        {
            foreach (var g in glows) { if (g.t != null) Kill(g.t.gameObject); Kill(g.own); }
            glows.Clear();
        }

        void Glow(Mesh mesh, Material mat, Transform on, Vector3 pos, Quaternion rot, Vector3 scale, bool own = false)
        {
            if (mesh == null || mat == null || on == null) { if (own) Kill(mesh); return; }
            var go = new GameObject("Lit");
            go.layer = bodyRoot.gameObject.layer;
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            var t = go.transform;
            t.SetParent(on, false);
            t.localPosition = pos; t.localRotation = rot; t.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = LitOf(mat);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.renderingLayerMask = bodyRenderer.renderingLayerMask;
            glows.Add(new Glowing { t = t, r = r, rest = pos, own = own ? mesh : null });
        }

        static bool Named(string piece, string asked) =>
            asked.EndsWith("*") ? piece.StartsWith(asked.Substring(0, asked.Length - 1), System.StringComparison.Ordinal) : piece == asked;

        /// <summary>Light what was asked for. False: what holds it is still loading.</summary>
        bool Light()
        {
            if (view == InspectView.Bay)
            {
                var bay = CarEngineBay.Of(bodyFilter);
                // (a bent car's bay takes its shape a few frames after the car: nothing is said about a part before it has it)
                if (bay != null && !Application.isPlaying) bay.Follow();
                if (bay == null || !bay.Ready || !bay.Shown || !bay.CrushSettled) return false;
                litShape = bay.ShapeNo;
                bool bent = CrashBody.VersionOf(bodyFilter) != 0;
                foreach (var n in lit)
                    if (bent) { if (bay.BentPieceAt(n, out var cut, out var under, out var its)) Glow(cut, its, under, Vector3.zero, Quaternion.identity, Vector3.one, true); }
                    else if (bay.PieceAt(n, out var mesh, out var on, out var pos, out var rot, out var scale, out var mat))
                        Glow(mesh, mat, on, pos, rot, scale);
                return true;
            }
            if (view == InspectView.Engine)
            {
                if (enginePieces.Count == 0) return false;
                foreach (var p in enginePieces)
                {
                    if (p == null || !p.gameObject.activeInHierarchy) continue;
                    foreach (var n in lit)
                        if (Named(p.name, n)) { Glow(p.sharedMesh, p.GetComponent<MeshRenderer>().sharedMaterial, p.transform, Vector3.zero, Quaternion.identity, Vector3.one); break; }
                }
                return true;
            }
            if (view == InspectView.Under && (inspectionGear == null || !inspectionGear.Inspecting)) return false;
            if (view == InspectView.Wheels)
            {
                if (!wheelsOff) return true;                       // (they are on: nothing to see behind them)
                if (brakesDue && !detailedBrakes) return false;    // (the set is on its way)
            }
            rig.GetComponentsInChildren(false, gearFilters);
            foreach (var f in gearFilters)
            {
                if (f.sharedMesh == null) continue;
                foreach (var n in lit)
                {
                    if (!Named(f.name, n)) continue;
                    var r = f.GetComponent<MeshRenderer>();
                    if (r != null && r.enabled) Glow(f.sharedMesh, r.sharedMaterial, f.transform, Vector3.zero, Quaternion.identity, Vector3.one);
                    break;
                }
            }
            gearFilters.Clear();
            return true;
        }
        readonly List<MeshFilter> gearFilters = new List<MeshFilter>(160);

        bool GlowBox(out Bounds b)
        {
            b = default; bool any = false;
            foreach (var g in glows)
            {
                if (g.r == null) continue;
                if (!any) { b = g.r.bounds; any = true; } else b.Encapsulate(g.r.bounds);
            }
            return any;
        }

        // ------------------------------------------------------------------
        //  The engine out of the car
        // ------------------------------------------------------------------

        Transform engineStand;
        readonly List<MeshFilter> enginePieces = new List<MeshFilter>();
        string engineKeyShown, engineKeyUsed, kitKeyUsed;

        /// <summary>Which pieces of the bay stand round it on its own: what the cooling is, and the battery when it is asked for.</summary>
        static bool KitStands(string name, string[] lit)
        {
            if (lit == null) return false;
            bool cooling = System.Array.IndexOf(lit, "Bay_Radiator") >= 0 || System.Array.IndexOf(lit, "Bay_Fan") >= 0 ||
                           System.Array.IndexOf(lit, "Bay_Overflow") >= 0 || System.Array.IndexOf(lit, "Bay_CoolantLine") >= 0 ||
                           System.Array.IndexOf(lit, "+cooling") >= 0;
            // (what is asked for behind the radiator and the fan: they are off the car)
            bool pump = System.Array.IndexOf(lit, "Eng_WaterPump") >= 0 || System.Array.IndexOf(lit, "+pump") >= 0, fan = System.Array.IndexOf(lit, "Bay_Fan") >= 0;
            switch (name)
            {
                case "Bay_Fan_Clutch": return cooling && !pump;    // (it hides the whole front of the engine: only with the cooling)
                case "Bay_Fan": return cooling && !pump;
                case "Bay_Radiator": case "Bay_CoolantLine": case "Bay_RadiatorTabs": return cooling && !pump && !fan;
                case "Bay_Overflow": return cooling && !pump;
                case "Bay_Battery": case "Bay_BatteryTray": return System.Array.IndexOf(lit, "Bay_Battery") >= 0;
                default: return false;
            }
        }

        void MakeEngine()
        {
            var pdef = CarParts.PartsDef(Shown) ?? Shown;
            var c = EngineLibrary.Choose(inspectSpec, pdef);
            string ek = EngineReal.Engine(c), kk = EngineReal.Kit(c);
            string key = ek + "/" + c.gearbox + "/" + c.turbos + "/" + c.electricFan;
            if (engineStand != null && key == engineKeyShown) { ShowEngine(); return; }
            var ed = CarEngineBay.EngineAssets.Get(ek); var kd = CarEngineBay.EngineAssets.Get(kk);
            if (ed == null || kd == null) { if (engineStand != null && key != engineKeyShown) DropEngine(); return; }
            DropEngine();
            CarEngineBay.EngineAssets.Use(ek, 1); CarEngineBay.EngineAssets.Use(kk, 1);
            engineKeyUsed = ek; kitKeyUsed = kk; engineKeyShown = key;
            engineStand = new GameObject("InspectEngine").transform;
            engineStand.gameObject.layer = bodyRoot.gameObject.layer;
            engineStand.SetParent(rig.parent, false);
            engineStand.localPosition = new Vector3(150f, 0f, 0f);       // (past the far plane: neither is in the other's picture)
            engineStand.localRotation = Quaternion.Euler(0f, 90f, 0f);   // (as the pinned car stands)
            bool hd = PlatformProfile.PC, across = c.layout == EngineLayout.Transverse;
            // the engine's frame (crank along +Y to the timing end, +Z up the bore) as a car carries it
            var turn = Quaternion.Euler(0f, 180f, 0f) * (across ? new Quaternion(0.5f, 0.5f, 0.5f, -0.5f) : new Quaternion(-0.7071068f, 0f, 0f, 0.7071068f));
            foreach (var p in ed.pieces)
            {
                if (!CarEngineBay.Wanted(c, p)) continue;
                Piece(p.name, hd ? p.hd : p.low, ed.material, Vector3.zero, turn, Vector3.one);
            }
            foreach (var p in kd.pieces)
            {
                if (!CarEngineBay.Wanted(c, p)) continue;
                bool fan = p.name == "Bay_Fan_Clutch";
                if (p.onEngine) Piece(p.name, hd ? p.hd : p.low, kd.material, fan ? turn * ed.fanPos : Vector3.zero, turn, fan ? ed.fanScale : Vector3.one);
                else Piece(p.name, hd ? p.hd : p.low, kd.material, across ? p.defaultTransverse : p.defaultLongitudinal, Quaternion.identity, Vector3.one);
            }
            // on the floor, not in it, with a shadow under it
            var b = EngineBox();
            foreach (var f in enginePieces) f.transform.localPosition += Vector3.up * (engineStand.position.y + 0.03f - b.min.y);
            b = EngineBox();
            var sh = new GameObject("Shadow").transform;
            sh.SetParent(engineStand, false);
            sh.position = new Vector3(b.center.x, engineStand.position.y + 0.004f, b.center.z);
            sh.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sh.localScale = new Vector3(b.size.z * 1.5f, b.size.x * 1.35f, 1f);
            sh.gameObject.AddComponent<MeshFilter>().sharedMesh = ShadowQuad;
            sh.gameObject.AddComponent<MeshRenderer>().sharedMaterial = ShadowMat;
            ShowEngine();
            aimDue = true;
        }

        void Piece(string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            if (mesh == null) return;
            var go = new GameObject(name);
            go.layer = bodyRoot.gameObject.layer;
            go.transform.SetParent(engineStand, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            var f = go.AddComponent<MeshFilter>(); f.sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.renderingLayerMask = bodyRenderer.renderingLayerMask;
            enginePieces.Add(f);
        }

        void ShowEngine()
        {
            engineStand.gameObject.SetActive(true);
            foreach (var f in enginePieces)
                if (f != null && f.name.StartsWith("Bay_", System.StringComparison.Ordinal)) f.gameObject.SetActive(KitStands(f.name, lit));
        }

        Bounds EngineBox()
        {
            var b = new Bounds(engineStand != null ? engineStand.position + Vector3.up * 0.35f : rig.position, Vector3.one * 0.7f); bool any = false;
            foreach (var f in enginePieces)
            {
                if (f == null || !f.gameObject.activeSelf) continue;
                var r = f.GetComponent<MeshRenderer>();
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        void DropEngine()
        {
            if (engineStand != null) Kill(engineStand.gameObject);
            engineStand = null; enginePieces.Clear(); engineKeyShown = null;
            if (engineKeyUsed != null) CarEngineBay.EngineAssets.Use(engineKeyUsed, -1);
            if (kitKeyUsed != null) CarEngineBay.EngineAssets.Use(kitKeyUsed, -1);
            engineKeyUsed = kitKeyUsed = null;
        }

        // ------------------------------------------------------------------
        //  Hub, disc and caliper where a wheel is off (every car)
        // ------------------------------------------------------------------

        /// <summary>The set (Resources/RunningGearHD/brakes): twelve pieces modelled round a wheel of this radius, four corners.</summary>
        const string BrakeSet = "RunningGearHD/brakes";
        const float BrakeSetWheel = 0.3135f;
        static ResourceRequest brakeAsk;
        static GameObject brakeSet;
        static bool brakeNone;
        readonly Transform[] brakeCorner = new Transform[4];
        /// <summary>The set is wanted and not in yet.</summary>
        bool brakesDue;
        /// <summary>The picture tools: 0 by the shell, 1 always the set, 2 nothing in the arch.</summary>
        public static int BrakesFor;

        static GameObject BrakeSource()
        {
            if (brakeSet != null || brakeNone) return brakeSet;
            if (!Application.isPlaying) brakeSet = PSXTexDecode.LoadPrefab(BrakeSet);
            else
            {
                if (brakeAsk == null) brakeAsk = Resources.LoadAsync<GameObject>(BrakeSet);
                if (!brakeAsk.isDone) return null;
                brakeSet = brakeAsk.asset as GameObject;
                brakeAsk = null;
            }
            if (brakeSet == null) { brakeNone = true; return null; }
            foreach (var r in brakeSet.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null) { CarHD.KeepOwn(r.sharedMaterial); PSXTexDecode.Stamp(r.sharedMaterial); }
            return brakeSet;
        }

        /// <summary>The modelled brakes at every hub, or none of them. True: they are what is drawn (or on their way).</summary>
        bool ModelledBrakes(bool on)
        {
            if (!on && brakeCorner[0] != null && freeAt <= 0f && Application.isPlaying) freeAt = Time.unscaledTime + 3f;
            brakesDue = false;
            bool have = on && PlatformProfile.PC && CarHD.Want && !brakeNone;
            var src = have ? BrakeSource() : null;
            if (have && src == null) { if (brakeNone) have = false; else brakesDue = true; }
            for (int i = 0; i < 4; i++)
            {
                if (src != null && brakeCorner[i] == null && wheelFilters[i] != null)
                {
                    string at = "_" + new[] { "FL", "FR", "RL", "RR" }[i];
                    var corner = new GameObject("BrakeSet" + at).transform;
                    corner.gameObject.layer = bodyRoot.gameObject.layer;
                    corner.SetParent(wheelFilters[i].transform.parent, false);
                    foreach (var f in src.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!f.name.EndsWith(at, System.StringComparison.Ordinal)) continue;
                        var go = new GameObject(f.name);
                        go.layer = corner.gameObject.layer;
                        go.transform.SetParent(corner, false);
                        go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                        var r = go.AddComponent<MeshRenderer>();
                        r.sharedMaterial = f.GetComponent<MeshRenderer>().sharedMaterial;
                        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                        r.renderingLayerMask = bodyRenderer.renderingLayerMask;
                    }
                    brakeCorner[i] = corner;
                }
                if (brakeCorner[i] == null) continue;
                brakeCorner[i].gameObject.SetActive(src != null);
                if (src == null) continue;
                brakeCorner[i].localPosition = wheelFilters[i].transform.localPosition;
                brakeCorner[i].localRotation = Quaternion.identity;
                brakeCorner[i].localScale = Vector3.one * (brakeRadius[i] / BrakeSetWheel);
            }
            return have;
        }
    }

    /// <summary>The inspection picture under a hand: drag turns and tilts, the wheel and two fingers zoom. Nothing on the page moves.</summary>
    public class InspectHand : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        public CarViewer viewer;
        float pinch = -1f;
        const float TurnPerPx = 0.35f, TiltPerPx = 0.28f;

        /// <summary>A gesture feels the same whatever the picture is drawn at: per pixel of a 1080 line screen.</summary>
        static float Px => 1080f / Mathf.Max(320f, Screen.height);

        /// <summary>A press that did not turn it (the page: the picture fills it).</summary>
        public System.Action pressed;

        public void OnBeginDrag(PointerEventData e) { }

        public void OnPointerClick(PointerEventData e)
        {
            if (!e.dragging && pinch < 0f && e.button == PointerEventData.InputButton.Left) pressed?.Invoke();
        }

        public void OnDrag(PointerEventData e)
        {
            if (viewer == null || pinch > 0f) return;
            viewer.InspectTurn(e.delta.x * TurnPerPx * Px, -e.delta.y * TiltPerPx * Px);
        }

        public void OnScroll(PointerEventData e)
        {
            if (viewer == null || e.scrollDelta.y == 0f) return;
            viewer.InspectZoom(Mathf.Exp(-Mathf.Clamp(e.scrollDelta.y, -1f, 1f) * 0.14f));
        }

        void Update()
        {
            var ts = UnityEngine.InputSystem.Touchscreen.current;
            if (ts == null || viewer == null) { pinch = -1f; return; }
            Vector2 a = default, b = default; int n = 0;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (n == 0) a = t.position.ReadValue(); else if (n == 1) b = t.position.ReadValue();
                n++;
            }
            if (n != 2 || !Over(a) || !Over(b)) { pinch = -1f; return; }
            float d = (a - b).magnitude;
            if (pinch > 1f && d > 1f) viewer.InspectZoom(pinch / d);
            pinch = d;
        }

        bool Over(Vector2 p)
        {
            var c = GetComponentInParent<Canvas>();
            var cam = c != null && c.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? c.rootCanvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, p, cam);
        }
    }
}
