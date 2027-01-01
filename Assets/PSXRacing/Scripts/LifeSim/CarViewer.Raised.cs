using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE CAR AS IT STANDS (garage154): up on four axle stands or on the lift's arms, in the garage's picture and in INSPECT's from below.
    /// Stand and arms are the room's own (EnvRoomPlans.Stand, the pack's lift), cut out of its baked pieces once: one stand of the two in the
    /// corner, and each arm by itself, to turn and run out to the car's jacking points. Those are read off the shell: under the sill, a hand
    /// behind the front wheel and a hand ahead of the rear one. The car is lifted for the room's frame only (HangCar) and put back after it.
    /// </summary>
    public partial class CarViewer
    {
        /// <summary>How the car that is shown stands (LifeHomeScreen.StandsOn; said before AttachGarage and ShowInspect, read by nothing else).</summary>
        public Toolbox.Raise CarUp;

        const float StandLow = 0.381f, StandPost = 0.05f;    // an axle stand as it lies in the corner, and how far its post is drawn out for a car
        const float HangDown = 0.08f;                        // how far a wheel in the air hangs out of its arch
        const float LiftHigh = 1.15f, UnderOpener = 2.34f;   // how high the lift goes, and what the room leaves: the door's opener under its ceiling
        const float PadTop = 0.145f, PastWheel = 0.20f;      // the lift's pads as its arms lie on the floor; from the tire to the jacking point
        static readonly Vector3 StandIn = new Vector3(2.38f, 0f, -1.75f);      // the stand that is taken (the other one lies at z -1.32), and its turn
        const float StandTurn = 12f, StandsPart = -1.535f;
        static readonly Vector3 ArmFoot = new Vector3(1.47f, 0f, 0.03f), ArmPad = new Vector3(0.907f, 0f, 0.367f);

        static Mesh standLegs, standTop, liftSlide;
        static readonly Mesh[] liftArm = new Mesh[4];

        /// <summary>How far the car in the garage is off its own height, metres.</summary>
        float raisedBy;
        Transform roomHolders; string roomHoldersFor = "";

        // ------------------------------------------------------------------
        //  Where a car is held
        // ------------------------------------------------------------------

        /// <summary>The left sill's two jacking points in the car's own frame, as high as the sill is there.</summary>
        Vector3 jackF, jackR;
        CarModelDef jackOf; CarModelLibrary.SpecGeometry jackGeo;
        /// <summary>(tools) where the car shown is held: front, rear.</summary>
        public (Vector3 front, Vector3 rear, float up) HeldAt => (jackF, jackR, raisedBy);
        /// <summary>(tools) how far this car would go up on that.</summary>
        public float UpOn(Toolbox.Raise on) { CarUp = on; return UpBy(); }

        void FindJackPoints()
        {
            if (jackOf == Shown && jackGeo.Equals(shownGeo)) return;
            jackOf = Shown; jackGeo = shownGeo;
            OnFoot.CarShell.StandPlace(Shown, shownFit, 0, out var plain, out _);
            float floor = Shown.colliderCenter.y + shownFit.dy - Shown.colliderSize.y * 0.5f;
            jackF = new Vector3(-Mathf.Abs(plain.x), floor, shownFit.Hub(0).z - shownFit.radiusF - PastWheel + shownSlide.z);
            jackR = new Vector3(jackF.x, floor, shownFit.Hub(2).z + shownFit.radiusR + PastWheel + shownSlide.z);
            var mesh = Shown.bodyMesh;
            if (mesh == null || !mesh.isReadable) return;
            var M = rig.worldToLocalMatrix * bodyRoot.localToWorldMatrix;
            var v = mesh.vertices; var t = mesh.triangles;
            for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
            SillAt(v, t, ref jackF); SillAt(v, t, ref jackR);
        }

        static readonly List<(Vector2 a, Vector2 b)> across = new List<(Vector2, Vector2)>();

        /// <summary>The shell cut across at the point's z: under the outer edge of its left sill, a weld's width in, and as high as its lowest edge there.</summary>
        static void SillAt(Vector3[] v, int[] t, ref Vector3 p)
        {
            across.Clear(); float z = p.z, low = float.MaxValue;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (a.x > 0f && b.x > 0f && c.x > 0f) continue;
                bool fa = a.z < z, fb = b.z < z, fc = c.z < z;
                if (fa == fb && fb == fc) continue;
                // (the corner that lies alone on its side: both cuts run from it)
                Vector3 one = fa == fb ? c : fa == fc ? b : a, two = fa == fb ? a : fa == fc ? a : b, three = fa == fb ? b : c;
                Vector3 q = Vector3.LerpUnclamped(one, two, (z - one.z) / (two.z - one.z)), r = Vector3.LerpUnclamped(one, three, (z - one.z) / (three.z - one.z));
                across.Add((q, r)); low = Mathf.Min(low, Mathf.Min(q.y, r.y));
            }
            float edge = 0f;
            foreach (var (a, b) in across) { if (a.y < low + 0.22f) edge = Mathf.Min(edge, a.x); if (b.y < low + 0.22f) edge = Mathf.Min(edge, b.x); }
            float x = edge + 0.09f, from = edge - 0.001f, to = x + 0.05f, y = float.MaxValue;
            foreach (var (a, b) in across)
            {
                Vector2 l = a.x < b.x ? a : b, r = a.x < b.x ? b : a;
                if (r.x < from || l.x > to) continue;
                float w = Mathf.Max(r.x - l.x, 1e-5f);
                y = Mathf.Min(y, Mathf.Min(Mathf.Lerp(l.y, r.y, (from - l.x) / w), Mathf.Lerp(l.y, r.y, (to - l.x) / w)));
            }
            if (x < -0.45f && x > -1.1f && y > 0.04f && y < 0.75f) { p.x = x; p.y = y; }
        }

        /// <summary>Metres the car goes up: till it sits on its stands, or as high as the lift and the ceiling let it.</summary>
        float UpBy()
        {
            if (CarUp == Toolbox.Raise.Ground || Shown == null) return 0f;
            FindJackPoints();
            float stands = Mathf.Max(0.12f, StandLow + StandPost - Mathf.Min(jackF.y, jackR.y));
            return CarUp == Toolbox.Raise.Stands ? stands : Mathf.Max(stands, Mathf.Min(LiftHigh, UnderOpener - carHeight));
        }

        // ------------------------------------------------------------------
        //  What holds it
        // ------------------------------------------------------------------

        /// <summary>The pieces of a baked mesh that lie where <paramref name="keep"/> says, in a frame of their own.</summary>
        static Mesh Cut(Mesh m, System.Predicate<Vector3> keep, Matrix4x4 to)
        {
            if (m == null || !m.isReadable) return null;
            var v = m.vertices; var n = m.normals; var g = m.tangents; var uv = m.uv; var uv2 = m.uv2; var t = m.triangles;
            var at = new Dictionary<int, int>(); var tri = new List<int>();
            var V = new List<Vector3>(); var N = new List<Vector3>(); var G = new List<Vector4>(); var U = new List<Vector2>(); var L = new List<Vector2>();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                if (!keep((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int s = t[i + k];
                    if (!at.TryGetValue(s, out int d))
                    {
                        at[s] = d = V.Count; var w = to.MultiplyVector(g[s]);
                        V.Add(to.MultiplyPoint3x4(v[s])); N.Add(to.MultiplyVector(n[s])); G.Add(new Vector4(w.x, w.y, w.z, g[s].w)); U.Add(uv[s]); L.Add(uv2[s]);
                    }
                    tri.Add(d);
                }
            }
            if (tri.Count == 0) return null;
            var made = new Mesh { name = m.name + " one", hideFlags = HideFlags.DontSave };
            made.SetVertices(V); made.SetNormals(N); made.SetTangents(G); made.SetUVs(0, U); made.SetUVs(1, L); made.SetTriangles(tri, 0);
            made.RecalculateBounds();
            return made;
        }

        /// <summary>One stand and the four arms out of the room's pieces; they stay when the room goes (INSPECT draws them too).</summary>
        void TakeHolders()
        {
            if (standLegs == null && garageThings.TryGetValue("stands", out var stands) && stands != null)
            {
                var back = Matrix4x4.TRS(StandIn, Quaternion.Euler(0f, StandTurn, 0f), Vector3.one).inverse;
                foreach (var f in stands.GetComponentsInChildren<MeshFilter>(true))
                    if (f.name.StartsWith("Tin")) standTop = Cut(f.sharedMesh, p => p.z < StandsPart, back);
                    else if (f.name.StartsWith("JackRed")) standLegs = Cut(f.sharedMesh, p => p.z < StandsPart, back);
            }
            if (liftSlide == null && garageThings.TryGetValue("lift", out var lift) && lift != null)
                foreach (var f in lift.GetComponentsInChildren<MeshFilter>(true))
                    if (f.name.StartsWith("Craneleg"))
                        for (int i = 0; i < 4; i++)
                        {
                            Vector3 side = new Vector3((i & 1) == 0 ? -1f : 1f, 1f, i < 2 ? -1f : 1f), foot = Vector3.Scale(ArmFoot, side), pad = Vector3.Scale(ArmPad, side);
                            liftArm[i] = Cut(f.sharedMesh, p => p.x * side.x > 0f && p.z * side.z > 0f, Matrix4x4.TRS(foot, Quaternion.LookRotation(pad - foot), Vector3.one).inverse);
                        }
                    else if (f.name.StartsWith("Crane")) liftSlide = Cut(f.sharedMesh, p => true, Matrix4x4.identity);
        }

        /// <summary>Under <paramref name="root"/> (on the floor, the car's nose to -z as it is backed in): four stands, or the lift's arms and the
        /// slides they hang on. The looks: a stand's legs, its post, the arms, the slides.</summary>
        void BuildHolders(Transform root, float up, Material legs, Material post, Material arms, Material slides, bool soft)
        {
            Transform Bit(Transform on, string name, Mesh mesh, Material mat)
            {
                var go = new GameObject(name); go.layer = root.gameObject.layer; go.transform.SetParent(on, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.renderingLayerMask = bodyRenderer.renderingLayerMask;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                return go.transform;
            }
            bool lift = CarUp == Toolbox.Raise.Lift;
            for (int i = 0; i < 4; i++)
            {
                var j = i < 2 ? jackF : jackR; float s = (i & 1) == 0 ? -1f : 1f, e = i < 2 ? -1f : 1f;
                var under = new Vector3(s * Mathf.Abs(j.x), j.y + up, -j.z);
                if (lift)
                {
                    if (liftArm[i] == null) continue;
                    var foot = new Vector3(s * ArmFoot.x, 0f, e * ArmFoot.z); var way = new Vector3(under.x - foot.x, 0f, under.z - foot.z);
                    var a = Bit(root, "Arm" + i, liftArm[i], arms);
                    a.localPosition = foot + Vector3.up * (under.y - PadTop); a.localRotation = Quaternion.LookRotation(way);
                    a.localScale = new Vector3(1f, 1f, way.magnitude / (ArmPad - ArmFoot).magnitude);   // (its outer half runs out of the inner one)
                    continue;
                }
                // the saddle along the sill; what the post cannot reach, the stand itself is taller
                float draw = Mathf.Clamp(under.y - StandLow, 0f, StandPost);
                var st = new GameObject("Stand" + i).transform; st.gameObject.layer = root.gameObject.layer; st.SetParent(root, false);
                st.localPosition = new Vector3(under.x, 0f, under.z); st.localRotation = Quaternion.Euler(0f, 90f, 0f);
                st.localScale = new Vector3(1f, standLegs != null ? under.y / (StandLow + draw) : under.y, 1f);
                Bit(st, "Legs", standLegs != null ? standLegs : OnFoot.CarShell.StandMesh(), legs);
                if (standLegs != null && standTop != null) Bit(st, "Post", standTop, post).localPosition = Vector3.up * draw;
                if (soft) Soft(root, under.x, under.z, 0.46f, 0.46f);
            }
            if (lift && liftSlide != null) Bit(root, "Slides", liftSlide, slides).localPosition = Vector3.up * (Mathf.Min(jackF.y, jackR.y) + up - PadTop);
        }

        // ------------------------------------------------------------------
        //  In the garage
        // ------------------------------------------------------------------

        /// <summary>He has it up in there: the stands are under it and not in the corner, the lift's arms are at its sills.</summary>
        bool UpInGarage(Toolbox.Raise on) => garage && !carGone && Shown != null && CarUp == on;

        void DressRaise()
        {
            raisedBy = garage && !carGone ? UpBy() : 0f;
            bool lift = raisedBy > 0f && CarUp == Toolbox.Raise.Lift;
            TakeHolders();
            string key = raisedBy > 0f ? (int)CarUp + "/" + shownKey + "/" + jackF + jackR + raisedBy : "";
            if (roomHolders == null || key != roomHoldersFor)
            {
                if (roomHolders != null) Kill(roomHolders.gameObject);
                roomHolders = null; roomHoldersFor = key;
                if (key != "")
                {
                    roomHolders = new GameObject("HeldUp").transform;
                    roomHolders.SetParent(lift ? garageThings["lift"] : room.transform, false);
                    roomHolders.gameObject.layer = roomHolders.parent.gameObject.layer;
                    BuildHolders(roomHolders, raisedBy, LookOf("stands", "JackRed"), LookOf("stands", "Tin"), LookOf("lift", "Craneleg"), LookOf("lift", "CraneL"), true);
                    if (lift && garageLit == "lift") Tint("lift", true);
                }
            }
            if (garageThings.TryGetValue("lift", out var l) && l != null)
                foreach (Transform c in l) if (c.name.StartsWith("Crane")) { bool on = !lift || liftSlide == null; if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }
        }

        Material LookOf(string thing, string name)
        {
            if (garageThings.TryGetValue(thing, out var t) && t != null)
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith(name, System.StringComparison.Ordinal)) return r.sharedMaterial;
            return OnFoot.CarShell.StandMaterial(wheelRenderers[0].sharedMaterial);
        }

        readonly List<(Transform t, Vector3 at)> hung = new List<(Transform, Vector3)>(16);

        /// <summary>For one frame: the car up, its wheels (or what is left at the hubs) hanging. Off: everything to the hair where it was, so that
        /// no other page, and nothing that rides on the car, knows of it.</summary>
        void HangCar(bool on)
        {
            foreach (var h in hung) if (h.t != null) h.t.localPosition = h.at;
            hung.Clear();
            on &= raisedBy > 0f;
            void Move(Transform t, float by) { if (t == null) return; hung.Add((t, t.localPosition)); t.localPosition += Vector3.up * by; }
            if (on) Move(rig, raisedBy);
            for (int i = 0; i < 4; i++)
            {
                if (standRenderers[i] != null) standRenderers[i].enabled = wheelsOff && !on;   // (the plain ones a car without wheels has elsewhere)
                if (!on) continue;
                if (wheelFilters[i] != null) Move(wheelFilters[i].transform, -HangDown);
                if (brakeRenderers[i] != null) Move(brakeRenderers[i].transform, -HangDown);
                Move(brakeCorner[i], -HangDown);
            }
        }

        // ------------------------------------------------------------------
        //  In INSPECT, from below
        // ------------------------------------------------------------------

        Transform inspectHolders; string inspectHoldersFor = "";
        bool heldInView;
        readonly Dictionary<Color32, Material> plainLooks = new Dictionary<Color32, Material>();

        /// <summary>One colour, in the shader the car's wheels wear: in that picture there is no room whose light the room's own looks need.</summary>
        Material PlainLook(byte r, byte g, byte b)
        {
            var c = new Color32(r, g, b, 255);
            if (plainLooks.TryGetValue(c, out var m) && m != null) return m;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(new[] { c }); tex.Apply(false);
            m = new Material(wheelRenderers[0].sharedMaterial) { name = "Held", hideFlags = HideFlags.DontSave, mainTexture = tex };
            PaintMix.Clear(m); PSXTexDecode.Stamp(m);
            return plainLooks[c] = m;
        }

        /// <summary>The raised car from below stands on what holds it up. The car keeps its height there, so its floor is lower.</summary>
        void InspectHeld(bool on)
        {
            float up = on ? UpBy() : 0f;
            heldInView = up > 0f;
            string key = heldInView ? (int)CarUp + "/" + shownKey + "/" + jackF + jackR + up : inspectHoldersFor;
            if (key != inspectHoldersFor)
            {
                if (inspectHolders != null) Kill(inspectHolders.gameObject);
                inspectHoldersFor = key;
                inspectHolders = new GameObject("HeldUp").transform; inspectHolders.gameObject.layer = bodyRoot.gameObject.layer;
                inspectHolders.SetParent(rig, false);
                inspectHolders.localPosition = Vector3.down * up; inspectHolders.localRotation = Quaternion.Euler(0f, 180f, 0f);
                BuildHolders(inspectHolders, up, PlainLook(150, 30, 24), PlainLook(118, 120, 124), PlainLook(186, 132, 26), PlainLook(52, 58, 92), false);
            }
            if (inspectHolders != null && inspectHolders.gameObject.activeSelf != heldInView) inspectHolders.gameObject.SetActive(heldInView);
        }
    }
}
