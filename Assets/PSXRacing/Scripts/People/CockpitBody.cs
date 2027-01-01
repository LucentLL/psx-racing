using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.People
{
    /// <summary>
    /// HIS OWN BODY IN THE COCKPIT (owner, 2026-12-31, PC152 slide 2: "More than just arms, I don't see the character model in the car. I'd like to see them use pedals
    /// accurately matching inputs, just like steering, gear shifting, and e-brake. This includes clutch and heeltoe"). The person he chose or made, from the shoulders
    /// down: chest, lap, legs and shoes under the cabin's own light (PSX/Cabin); no head, it would be round his own eye. The hands are CockpitArms' with their
    /// fingers, in the color of the person's own (or of his gloves). As far as his sleeves go it is his arm, from his shoulder to that wrist; from there on theirs.
    /// The feet do what the car's pedals do, and the pedals move (CockpitModel.Pedals.cs). LAB "cockpitbody", PSX_COCKPITBODY.
    /// </summary>
    public sealed class CockpitBody
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_COCKPITBODY") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>TOOLS: this figure and not the career's.</summary>
        public static int ForTools;

        readonly Transform root; readonly Transform[] pads = new Transform[3]; Transform rig; Transform[] bones; SkinnedMeshRenderer skin; Mesh mesh; Material cloth;
        PeopleKit.Figure fig; DriverMoves moves; CarController of; Vector3[] p; Quaternion[] q; int who = -1; bool dressed; float retry;
        public DriverMoves Moves => moves; public int Who => who;
        /// <summary>Where his sleeves end, in tenths from the shoulder (10 the elbow, 20 the wrist), and the color of his hands (linear).</summary>
        public int Sleeve { get; private set; } public Vector3 HandColor { get; private set; }

        public static CockpitBody Create(Transform model, int layer) => new CockpitBody(model, layer);

        CockpitBody(Transform model, int layer)
        {
            root = new GameObject("Driver").transform; root.gameObject.layer = layer; root.SetParent(model, false); var trim = CockpitModel.Mat("trim");
            if (CockpitModel.HasPedals) for (int k = 0; k < 3; k++) { var r = Make("Pedal" + k, layer).AddComponent<MeshRenderer>(); r.gameObject.AddComponent<MeshFilter>().sharedMesh = CockpitModel.PedalMesh[k]; r.sharedMaterial = trim; Plain(r); pads[k] = r.transform; }
            // (made here, empty: the cabin gathers its renderers once)
            rig = Make("Body", layer).transform; bones = new Transform[Limbs.Count]; for (int i = 0; i < bones.Length; i++) { bones[i] = new GameObject("b" + i).transform; bones[i].SetParent(rig, false); }
            skin = rig.gameObject.AddComponent<SkinnedMeshRenderer>(); skin.bones = bones; skin.quality = SkinQuality.Bone4; skin.updateWhenOffscreen = false; skin.enabled = false; Plain(skin);
        }
        GameObject Make(string n, int layer) { var g = new GameObject(n) { layer = layer }; g.transform.SetParent(root, false); return g; }
        static void Plain(Renderer r) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }

        public void Destroy() { Kill(mesh); Kill(cloth); }
        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        static int Wanted => !On || !PeopleKit.Ready ? 0 : ForTools > 0 ? ForTools : LifeSimManager.State != null && LifeSimManager.State.person != null ? LifeSimManager.State.person.Figure : PersonLook.Default;

        /// <summary>One frame, after the wheel and the hands (CockpitInterior).</summary>
        public void Tick(float dt, CarController car, CockpitArms arms, bool rhd, float wheelDeg)
        {
            if (root == null || CockpitModel.L == null) return; root.localPosition = new Vector3(CockpitModel.L.eye.x, 0f, 0f); root.localScale = new Vector3(rhd ? -1f : 1f, 1f, 1f);
            if (car != null && (moves == null || of != car)) { of = car; moves = new DriverMoves(car, 7); }
            if (moves != null) moves.Step(dt, 0f);
            for (int k = 0; k < 3; k++) if (pads[k] != null) { DriverMoves.Pedal(k, moves == null ? 0f : k == 0 ? moves.Clutch : k == 1 ? moves.Brake : moves.Gas, out var at, out var turn); pads[k].SetLocalPositionAndRotation(at, turn); }
            int want = Wanted; if (want != who || dressed && fig != null && fig.mesh == null) { who = want; Wear(want, arms); }
            bool sits = fig != null && moves != null; if (skin.enabled != sits) skin.enabled = sits; if (!sits) return;
            // seated as from outside, only back until his neck is behind and under the eye (the eye is the player's, not his)
            moves.Pose(fig, 0f, rhd, false, p, q); Vector3 eye = CockpitModel.L.eye, by = new Vector3(0f, Mathf.Clamp(eye.y - 0.17f - p[Limbs.Neck].y, -0.10f, 0.02f), Mathf.Clamp(eye.z - 0.075f - p[Limbs.Neck].z, -0.20f, 0f)); Limbs.Move(Limbs.Pelvis, by, p); Seat(); moves.Feet(fig, p, q);
            if (arms != null) for (int side = 0; side < 2; side++) Arm(side, arms, rhd, eye.x);
            for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(p[i], q[i]); var s = new Vector3(1f, squeeze, 1f); for (int i = Limbs.Pelvis; i <= Limbs.Chest; i++) bones[i].localScale = s;
        }

        /// <summary>ON the cushion and not in it. Behind a pane nobody sees the seat and he sits as deep as the roof asks for; here the player looks down his own lap. His neck stays
        /// where the eye needs it, his hips come up until the thighs lie on the cushion, and the trunk between is that much shorter (from above one cannot tell).</summary>
        void Seat()
        {
            float neck = p[Limbs.Neck].y, low = p[Limbs.Pelvis].y, want = Mathf.Clamp(CushionY + thigh, low, neck - 0.30f); squeeze = Mathf.Clamp((neck - want) / Mathf.Max(0.1f, neck - low), 0.5f, 1f); if (want <= low) return;
            Limbs.Move(Limbs.ThighL, Vector3.up * (want - low), p); Limbs.Move(Limbs.ThighR, Vector3.up * (want - low), p); for (int j = Limbs.Pelvis; j <= Limbs.Chest; j++) p[j].y = neck - (neck - p[j].y) * squeeze;
        }
        /// <summary>The cushion's top in the cabin's model (0.24 to 0.26 over its whole length), and how thick his thigh is under its bone.</summary>
        const float CushionY = 0.252f; float thigh = 0.08f, squeeze = 1f;
        float ThighUnder()
        {
            Vector3 a = fig.at[Limbs.ThighL], d = fig.at[Limbs.ShinL] - a; float most = 0f; for (int i = 0; i < fig.v.Length; i++) { if (Bone(i) != Limbs.ThighL) continue; float t = Vector3.Dot(fig.v[i] - a, d) / d.sqrMagnitude; if (t > 0.25f && t < 0.7f) most = Mathf.Max(most, a.z + d.z * t - fig.v[i].z); } return Mathf.Clamp(most * 0.9f, 0.06f, 0.12f);
        }

        /// <summary>His arm between his shoulder and the wrist of the hand that is drawn; the shoulder comes along when the hand is far away.</summary>
        void Arm(int model, CockpitArms arms, bool rhd, float eyeX)
        {
            bool left = model == 0 ^ rhd; int up = left ? Limbs.ArmL : Limbs.ArmR, mid = up + 1, end = up + 2; arms.Joints(model, out var elbow, out var wrist); Vector3 In(Vector3 v) => new Vector3((v.x - eyeX) * (rhd ? -1f : 1f), v.y, v.z); elbow = In(elbow); wrist = In(wrist);
            float len = (p[mid] - p[up]).magnitude + (p[end] - p[mid]).magnitude; Vector3 d = wrist - p[up]; float miss = d.magnitude - len * 0.985f; if (miss > 0f) Limbs.Move(up, d.normalized * Mathf.Min(miss, 0.12f), p);
            if (Sleeve >= 20) { var mean = (p[up] + wrist) * 0.5f; Limbs.Reach(up, mid, end, wrist, q[end], (elbow - mean).normalized * 3f, p, q); }
            else
            {
                // short sleeves: the arm that shows is the hand's own, so his sleeve lies along that one
                q[up] = Quaternion.FromToRotation(p[mid] - p[up], elbow - p[up]) * q[up]; Vector3 was = p[mid]; p[mid] = elbow; q[mid] = Quaternion.FromToRotation(p[end] - was, wrist - elbow) * q[mid]; p[end] = wrist;
            }
            var s = p[up]; arms.SewTo(model, Sleeve >= 20 ? (Vector3?)null : new Vector3(s.x * (rhd ? -1f : 1f) + eyeX, s.y, s.z));
        }

        // ---- who he is ---------------------------------------------------------------------------------------------------------------------
        void Wear(int id, CockpitArms arms)
        {
            Kill(mesh); mesh = null; dressed = false; fig = id > 0 ? PeopleKit.Load(id) : null; if (fig != null && (fig.bones != Limbs.Count || fig.LoopOf(Drivers.SeatKind) < 0)) fig = null; skin.enabled = fig != null; if (fig == null) { if (arms != null) arms.Undress(); return; }
            p = new Vector3[Limbs.Count]; q = new Quaternion[Limbs.Count]; thigh = ThighUnder(); float high = fig.at[Limbs.Neck].y + 0.03f; var pic = fig.color != null ? fig.color : fig.Sheet; Look(pic); int e = Sleeve; var tris = new List<int>(fig.tris.Length);
            for (int t = 0; t < fig.tris.Length; t += 3)
            {
                // (no corner of it may hang on the head, which is not there: long hair, the collar's upper edge)
                int b = Bone(fig.tris[t]); if (b == Limbs.Head || Bone(fig.tris[t + 1]) == Limbs.Head || Bone(fig.tris[t + 2]) == Limbs.Head || fig.v[fig.tris[t]].y > high || fig.v[fig.tris[t + 1]].y > high || fig.v[fig.tris[t + 2]].y > high || b == Limbs.HandL || b == Limbs.HandR || b == Limbs.FingersL || b == Limbs.FingersR) continue; int at = Along(t, b); if (at >= 0 && at >= e) continue;
                tris.Add(fig.tris[t]); tris.Add(fig.tris[t + 1]); tris.Add(fig.tris[t + 2]);
            }
            var bind = new Matrix4x4[Limbs.Count]; for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-fig.at[i]);
            var v = new List<Vector3>(fig.v); var n = new List<Vector3>(fig.n); var uv = new List<Vector2>(fig.uv); var bw = new List<BoneWeight>(fig.w); Close(v, n, uv, bw, tris);
            mesh = new Mesh { name = "Cockpit body " + id, hideFlags = HideFlags.DontSave }; mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0); mesh.boneWeights = bw.ToArray(); mesh.bindposes = bind; mesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0.2f), Vector3.one * 3f);
            if (cloth == null) { cloth = new Material(CockpitModel.Mat("trim")) { name = "Cockpit_skin_body", hideFlags = HideFlags.HideAndDontSave }; cloth.SetFloat("_CabPrintN", 0f); cloth.SetFloat("_CabPrintFlip", 0f); cloth.SetFloat("_Rough", 0.88f); CarDots.CabinMark(cloth); }
            cloth.SetTexture("_AtlasTex", pic); skin.sharedMesh = mesh; skin.sharedMaterial = cloth; skin.localBounds = new Bounds(new Vector3(0f, 0.5f, 0.2f), Vector3.one * 3f); dressed = true;
            if (arms != null) arms.Dress(HandColor, e >= 20 ? 0.05f : e > 10 ? arms.ForeLen * (20 - e) / 10f + 0.04f : e > 0 ? arms.ForeLen + arms.UpperLen * (10 - e) / 10f + 0.05f : 99f);
        }

        Vector2 darkest;
        /// <summary>The collar closed: nobody looks down into an empty shirt. Every open edge round the neck is joined to one dark point a little below it.</summary>
        void Close(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<BoneWeight> bw, List<int> tris)
        {
            var neck = fig.at[Limbs.Neck]; (int, int, int) Key(Vector3 a) => (Mathf.RoundToInt(a.x * 5000f), Mathf.RoundToInt(a.y * 5000f), Mathf.RoundToInt(a.z * 5000f)); var open = new Dictionary<((int, int, int), (int, int, int)), (int, int)>();
            for (int t = 0; t < tris.Count; t += 3) for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3]; Vector3 A = v[a], B = v[b]; bool near = A.y > neck.y - 0.13f && B.y > neck.y - 0.13f && Mathf.Abs(A.x - neck.x) < 0.15f && Mathf.Abs(B.x - neck.x) < 0.15f; if (!near) continue; var ka = Key(A); var kb = Key(B); if (ka.Equals(kb)) continue; if (!open.Remove((kb, ka))) open[(ka, kb)] = (a, b);
            }
            if (open.Count < 3) return; var mid = Vector3.zero; foreach (var (a, b) in open.Values) mid += (v[a] + v[b]) * 0.5f / open.Count; mid.y -= 0.025f; var w = new BoneWeight { boneIndex0 = Limbs.Chest, weight0 = 1f };
            foreach (var (a, b) in open.Values)
            {
                int o = v.Count; foreach (var q in new[] { v[a], v[b] }) { v.Add(q); n.Add(Vector3.up); uv.Add(darkest); } v.Add(mid); n.Add(Vector3.up); uv.Add(darkest); bw.Add(fig.w[a]); bw.Add(fig.w[b]); bw.Add(w);
                bool up = Vector3.Cross(v[o + 1] - v[o], v[o + 2] - v[o]).y > 0f; tris.Add(o); tris.Add(up ? o + 1 : o + 2); tris.Add(up ? o + 2 : o + 1);
            }
        }

        int Bone(int v) { var w = fig.w[v]; int b = w.boneIndex0; float m = w.weight0; if (w.weight1 > m) { b = w.boneIndex1; m = w.weight1; } if (w.weight2 > m) { b = w.boneIndex2; m = w.weight2; } if (w.weight3 > m) b = w.boneIndex3; return b; }

        /// <summary>Where along his arm a triangle is: 0..9 from the shoulder to the elbow, 10..19 on to the wrist; -1 = not on an arm.</summary>
        int Along(int t, int bone)
        {
            if (bone != Limbs.ArmL && bone != Limbs.ForeL && bone != Limbs.ArmR && bone != Limbs.ForeR) return -1; Vector3 a = fig.at[bone], d = fig.at[bone + 1] - a, c = (fig.v[fig.tris[t]] + fig.v[fig.tris[t + 1]] + fig.v[fig.tris[t + 2]]) / 3f;
            return Mathf.Clamp((int)(Vector3.Dot(c - a, d) / d.sqrMagnitude * 10f), 0, 9) + (bone == Limbs.ForeL || bone == Limbs.ForeR ? 10 : 0);
        }

        /// <summary>His hands' color out of his picture, and how far down the arm the same color goes; hands that are no color of his face are gloves.</summary>
        void Look(Texture pic)
        {
            HandColor = CockpitArms.SkinMean; Sleeve = 20; if (pic == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; const int N = 256;
            var rt = RenderTexture.GetTemporary(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var was = RenderTexture.active; Graphics.Blit(pic, rt); RenderTexture.active = rt; var t2 = new Texture2D(N, N, TextureFormat.RGB24, false); t2.ReadPixels(new Rect(0, 0, N, N), 0, 0, false); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); var px = t2.GetPixels32(); Kill(t2);
            Vector3 At(Vector2 uv) { var c = px[Mathf.Clamp((int)(Mathf.Repeat(uv.y, 1f) * N), 0, N - 1) * N + Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * N), 0, N - 1)]; return new Vector3(Mathf.GammaToLinearSpace(c.r / 255f), Mathf.GammaToLinearSpace(c.g / 255f), Mathf.GammaToLinearSpace(c.b / 255f)); }
            float Lum(Vector3 c) => c.x * 0.30f + c.y * 0.59f + c.z * 0.11f + 1e-4f; int tn = fig.tris.Length / 3; var see = new Vector3[tn * 4]; var bone = new int[tn]; float dark = 99f; var hx = new List<float>(); var hy = new List<float>(); var hz = new List<float>();
            for (int t = 0; t < tn; t++)
            {
                Vector2 a = fig.uv[fig.tris[t * 3]], b = fig.uv[fig.tris[t * 3 + 1]], c = fig.uv[fig.tris[t * 3 + 2]], m = (a + b + c) / 3f; see[t * 4] = At(m); see[t * 4 + 1] = At((m + a) * 0.5f); see[t * 4 + 2] = At((m + b) * 0.5f); see[t * 4 + 3] = At((m + c) * 0.5f); int j = bone[t] = Bone(fig.tris[t * 3]); if (j != Limbs.Head) { float l = Lum(see[t * 4]); if (l < dark) { dark = l; darkest = m; } }
                if (j == Limbs.HandL || j == Limbs.HandR || j == Limbs.FingersL || j == Limbs.FingersR) for (int k = 0; k < 4; k++) { var s = see[t * 4 + k]; hx.Add(s.x); hy.Add(s.y); hz.Add(s.z); }
            }
            if (hx.Count < 8) return; hx.Sort(); hy.Sort(); hz.Sort(); var h = new Vector3(hx[hx.Count / 2], hy[hy.Count / 2], hz[hz.Count / 2]); HandColor = h; float hl = Lum(h), hs = h.x + h.y + h.z + 1e-4f;
            float Like(int t) { float n = 0f; for (int k = 0; k < 4; k++) { var s = see[t * 4 + k]; float sum = s.x + s.y + s.z + 1e-4f; if (Mathf.Abs(Mathf.Log(Lum(s) / hl, 2f)) < 1f && Mathf.Abs(s.x / sum - h.x / hs) < 0.055f && Mathf.Abs(s.y / sum - h.y / hs) < 0.055f && Mathf.Abs(s.z / sum - h.z / hs) < 0.055f) n += 0.25f; } return n; }
            float face = 0f; int faces = 0; var share = new float[20]; var many = new int[20];
            for (int t = 0; t < tn; t++) { int j = bone[t]; if (j == Limbs.Head) { if (fig.n[fig.tris[t * 3]].z > 0.4f) { face += Like(t); faces++; } continue; } int at = Along(t * 3, j); if (at >= 0) { share[at] += Like(t); many[at]++; } }
            if (faces == 0 || face / faces < 0.12f) return;   // (gloves)
            // from the wrist up while it is skin; a watch or a band on it does not end the arm
            int e = 20, skinny = 0, other = 0; for (int b = 19; b >= 0; b--) { if (many[b] == 0) continue; if (share[b] / many[b] > 0.4f) { skinny++; other = 0; e = b; } else if (++other > (b >= 14 && skinny < 4 ? 3 : 0)) break; }
            // bare up to the shoulder, and his chest has the same color: that is no skin, it is a jacket as tan as his hands
            if (e <= 3) { float chest = 0f; int all = 0; for (int t = 0; t < tn; t++) if (bone[t] == Limbs.Spine || bone[t] == Limbs.Spine + 1 || bone[t] == Limbs.Chest) { chest += Like(t); all++; } if (all > 0 && chest / all > 0.35f) return; }
            Sleeve = e >= 16 || skinny < 3 ? 20 : e;
        }
    }
}
