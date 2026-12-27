using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE CAR ON THE ROLLERS (dyno, 2026-12-26). The turntable stands still, two steel drums lie in a slot in the floor under every
    /// driven axle, and the driven wheels turn on them. The body leans a little the way the engine's push twists it. Few parts on
    /// purpose: the tops of the drums, the slot's steel frame, the straps. The floor, the walls and the light are the room's.
    /// </summary>
    public partial class CarViewer
    {
        // ---------------- the numbers ----------------
        /// <summary>A drum's radius and how far each stands before and behind the axle, m; how far their tops are above the floor.</summary>
        const float DrumR = 0.20f, DrumApart = 0.235f, DrumUp = 0.055f;
        /// <summary>The body's lean and its squat at a full pull of a strong car, degrees.</summary>
        const float LeanDeg = 1.5f, SquatDeg = 0.7f;
        /// <summary>The wheels are never drawn turning by more than this in one picture: past it they stand still or run backward.</summary>
        const float MostPerFrame = 47f;

        bool rolling;
        float rollYaw, wheelTurn, drumTurn, lean;
        bool rollFront, rollRear;
        readonly Vector3[] wheelPos = new Vector3[4], hub = new Vector3[4];
        readonly Quaternion[] wheelRot = new Quaternion[4];
        Vector3 bodyPos;
        Quaternion bodyRot;
        bool rollSeated;
        Transform rollRoot;
        readonly System.Collections.Generic.List<Transform> drums = new System.Collections.Generic.List<Transform>();
        static Material drumMat, slotMat, frameMat, strapMat;

        /// <summary>m/s at the tread, and the push, 0..1 (one = 350 lb-ft at the wheels).</summary>
        public float RollSpeed, RollPush;
        public bool Rolling => rolling;

        /// <summary>Put the car shown on the rollers, turned so (0 = its tail to the camera). Call it after Show, before AttachStudio.</summary>
        public void OnRollers(bool front, bool rear, float turned)
        {
            EnsureRig();
            rolling = true;
            rollYaw = turned;
            yaw = turned;
            if (rollSeated && rollFront == front && rollRear == rear) return;
            Unseat();
            rollFront = front; rollRear = rear;
        }

        public void OffRollers()
        {
            if (!rolling && !rollSeated) return;
            rolling = false;
            Unseat();
            ResetStudioAngle();
        }

        void Unseat()
        {
            if (rollRoot != null) { if (Application.isPlaying) Destroy(rollRoot.gameObject); else DestroyImmediate(rollRoot.gameObject); }
            rollRoot = null;
            drums.Clear();
            if (rollSeated)
            {
                for (int i = 0; i < 4; i++) wheelFilters[i].transform.SetLocalPositionAndRotation(wheelPos[i], wheelRot[i]);
                bodyRoot.SetLocalPositionAndRotation(bodyPos, bodyRot);
            }
            rollSeated = false;
        }

        /// <summary>Another car was put on the stage: its wheels stand where Show put them.</summary>
        void RollersForget() { rollSeated = false; Unseat(); }

        void SeatOnRollers()
        {
            if (rollSeated || wheelFilters[0] == null || wheelFilters[0].sharedMesh == null) return;
            rollSeated = true;
            bodyPos = bodyRoot.localPosition; bodyRot = bodyRoot.localRotation;
            for (int i = 0; i < 4; i++)
            {
                var t = wheelFilters[i].transform;
                wheelPos[i] = t.localPosition; wheelRot[i] = t.localRotation;
                hub[i] = wheelPos[i] + wheelRot[i] * Vector3.Scale(t.localScale, wheelFilters[i].sharedMesh.bounds.center);
            }
            rollRoot = new GameObject("Rollers").transform;
            rollRoot.SetParent(rig, false);
            Paints();
            // (0 and 1 are the front wheels: CarModelLibrary.PlaceWheel)
            if (rollFront) Pit(0);
            if (rollRear) Pit(2);
            Straps();
        }

        void Pit(int first)
        {
            var b = wheelFilters[first].sharedMesh.bounds;
            float track = Mathf.Abs(hub[first].x), half = track + Mathf.Abs(wheelFilters[first].transform.localScale.x) * b.extents.x + 0.16f, z = hub[first].z;
            float cut = Mathf.Sqrt(DrumR * DrumR - (DrumR - DrumUp) * (DrumR - DrumUp));   // half a drum's width where the floor cuts it
            float deep = DrumApart + cut + 0.035f;
            Slab("Slot", new Vector3(0f, 0.004f, z), new Vector3(half * 2f, 0.004f, deep * 2f), slotMat);
            const float Rim = 0.055f, High = 0.016f;
            foreach (float s in new[] { -1f, 1f })
            {
                Slab("Frame", new Vector3(0f, High * 0.5f, z + s * (deep + Rim * 0.5f)), new Vector3(half * 2f + Rim * 2f, High, Rim), frameMat);
                Slab("Frame", new Vector3(s * (half + Rim * 0.5f), High * 0.5f, z), new Vector3(Rim, High, deep * 2f), frameMat);
                var d = new GameObject("Drum", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                d.SetParent(rollRoot, false);
                d.localPosition = new Vector3(0f, DrumUp - DrumR, z + s * DrumApart);
                d.localScale = new Vector3(half * 2f - 0.02f, DrumR, DrumR);
                d.GetComponent<MeshFilter>().sharedMesh = DrumMesh;
                d.GetComponent<MeshRenderer>().sharedMaterial = drumMat;
                drums.Add(d);
            }
        }

        void Slab(string name, Vector3 at, Vector3 size, Material m)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(rollRoot, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            go.GetComponent<MeshFilter>().sharedMesh = BoxMesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>A strap from each corner of both ends of the car down and out to the floor.</summary>
        void Straps()
        {
            float zF = float.MinValue, zR = float.MaxValue;
            for (int i = 0; i < 4; i++) { zF = Mathf.Max(zF, hub[i].z); zR = Mathf.Min(zR, hub[i].z); }
            float noseZ = carLength * 0.5f, x = Mathf.Abs(hub[2].x) * 0.62f;
            foreach (float side in new[] { -1f, 1f })
            {
                Strap(new Vector3(side * x, 0.27f, -noseZ + 0.22f), new Vector3(side * (x + 0.34f), 0.01f, -noseZ - 0.62f));
                Strap(new Vector3(side * x, 0.24f, noseZ - 0.22f), new Vector3(side * (x + 0.34f), 0.01f, noseZ + 0.62f));
            }
        }

        void Strap(Vector3 a, Vector3 b)
        {
            var go = new GameObject("Strap", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(rollRoot, false);
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.LookRotation(b - a, Vector3.up);
            go.transform.localScale = new Vector3(0.045f, 0.004f, Vector3.Distance(a, b));
            go.GetComponent<MeshFilter>().sharedMesh = BoxMesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = strapMat;
            Slab("Ring", new Vector3(b.x, 0.012f, b.z), new Vector3(0.10f, 0.024f, 0.10f), frameMat);
        }

        /// <summary>Before every picture: the wheels, the drums and the lean where they are now.</summary>
        void PoseRollers()
        {
            if (!rolling) return;
            SeatOnRollers();
            if (!rollSeated) return;
            float dt = Application.isPlaying ? Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f) : 0f;
            float r = Mathf.Max(0.2f, hub[2].y);
            float step = RollSpeed * dt / r * Mathf.Rad2Deg;
            wheelTurn = Mathf.Repeat(wheelTurn + Mathf.Min(step, MostPerFrame), 360f);
            drumTurn = Mathf.Repeat(drumTurn + Mathf.Min(step * r / DrumR, MostPerFrame), 360f);
            var spin = Quaternion.AngleAxis(wheelTurn, Vector3.right);
            for (int i = 0; i < 4; i++)
            {
                if (i < 2 ? !rollFront : !rollRear) continue;
                wheelFilters[i].transform.SetLocalPositionAndRotation(hub[i] + spin * (wheelPos[i] - hub[i]), spin * wheelRot[i]);
            }
            foreach (var d in drums) d.localRotation = Quaternion.AngleAxis(-drumTurn, Vector3.right);
            lean = dt > 0f ? Mathf.Lerp(lean, RollPush, 1f - Mathf.Exp(-6f * dt)) : RollPush;
            float shake = RollSpeed > 3f && dt > 0f ? (Mathf.PerlinNoise(Time.unscaledTime * 23f, 0.3f) - 0.5f) * 0.10f * Mathf.Clamp01(RollSpeed / 40f) : 0f;
            // the crank turns clockwise seen from the front of the car, so the body leans to its right; the driven end sits down
            var tip = Quaternion.Euler(-(rollRear ? 1f : -1f) * SquatDeg * lean, 0f, -LeanDeg * lean + shake);
            var pivot = new Vector3(0f, 0.30f, 0f);
            bodyRoot.SetLocalPositionAndRotation(pivot + tip * (bodyPos - pivot), tip * bodyRot);
        }

        // ---------------- meshes and paint ----------------

        static Mesh drumMesh, boxMesh;
        /// <summary>A cylinder of radius and length one along x, its texture once round and along.</summary>
        static Mesh DrumMesh
        {
            get
            {
                if (drumMesh != null) return drumMesh;
                const int K = 40;
                var v = new System.Collections.Generic.List<Vector3>(); var n = new System.Collections.Generic.List<Vector3>();
                var u = new System.Collections.Generic.List<Vector2>(); var t = new System.Collections.Generic.List<int>();
                for (int i = 0; i <= K; i++)
                {
                    float a = i * Mathf.PI * 2f / K;
                    var d = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    v.Add(d + Vector3.left * 0.5f); v.Add(d + Vector3.right * 0.5f); n.Add(d); n.Add(d);
                    u.Add(new Vector2(0f, i / (float)K)); u.Add(new Vector2(1f, i / (float)K));
                    if (i == 0) continue;
                    int k = i * 2;
                    t.AddRange(new[] { k - 2, k - 1, k, k, k - 1, k + 1 });
                }
                foreach (float s in new[] { -0.5f, 0.5f })
                {
                    int c = v.Count;
                    v.Add(new Vector3(s, 0f, 0f)); n.Add(new Vector3(Mathf.Sign(s), 0f, 0f)); u.Add(new Vector2(0.02f, 0.02f));
                    for (int i = 0; i <= K; i++)
                    {
                        float a = i * Mathf.PI * 2f / K;
                        v.Add(new Vector3(s, Mathf.Sin(a), Mathf.Cos(a))); n.Add(new Vector3(Mathf.Sign(s), 0f, 0f)); u.Add(new Vector2(0.02f, 0.02f));
                        if (i > 0) t.AddRange(s < 0f ? new[] { c, c + i + 1, c + i } : new[] { c, c + i, c + i + 1 });
                    }
                }
                drumMesh = new Mesh { name = "DynoDrum", hideFlags = HideFlags.DontSave };
                drumMesh.SetVertices(v); drumMesh.SetNormals(n); drumMesh.SetUVs(0, u); drumMesh.SetTriangles(t, 0);
                Whiten(drumMesh);
                return drumMesh;
            }
        }

        static Mesh BoxMesh
        {
            get
            {
                if (boxMesh != null) return boxMesh;
                var v = new System.Collections.Generic.List<Vector3>(); var n = new System.Collections.Generic.List<Vector3>();
                var u = new System.Collections.Generic.List<Vector2>(); var t = new System.Collections.Generic.List<int>();
                foreach (var d in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                {
                    var a = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up;
                    var b = Vector3.Cross(d, a);
                    int k = v.Count;
                    foreach (var p in new[] { -a - b, a - b, a + b, -a + b }) { v.Add((d + p) * 0.5f); n.Add(d); }
                    u.Add(Vector2.zero); u.Add(Vector2.right); u.Add(Vector2.one); u.Add(Vector2.up);
                    t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
                }
                boxMesh = new Mesh { name = "DynoBox", hideFlags = HideFlags.DontSave };
                boxMesh.SetVertices(v); boxMesh.SetNormals(n); boxMesh.SetUVs(0, u); boxMesh.SetTriangles(t, 0);
                Whiten(boxMesh);
                return boxMesh;
            }
        }

        static void Whiten(Mesh m)
        {
            var c = new Color32[m.vertexCount];
            for (int i = 0; i < c.Length; i++) c[i] = new Color32(255, 255, 255, 255);
            m.colors32 = c;
            m.RecalculateBounds();
        }

        void Paints()
        {
            if (drumMat != null) return;
            var from = wheelRenderers[0].sharedMaterial;
            Material M(string name, int w, int h, System.Func<int, int, Color32> px)
            {
                var m = new Material(from) { name = name, hideFlags = HideFlags.DontSave };
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
                var p = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) p[y * w + x] = px(x, y);
                tex.SetPixels32(p); tex.Apply(true);
                m.mainTexture = tex;
                PaintMix.Clear(m);
                PSXTexDecode.Stamp(m);
                return m;
            }
            Color32 G(float v, float warm = 0f) { byte b = (byte)Mathf.Clamp(v, 0f, 255f); return new Color32((byte)Mathf.Clamp(v + warm, 0f, 255f), b, (byte)Mathf.Clamp(v - warm, 0f, 255f), 255); }
            float Hash(int x, int y) => Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f, 1f);
            // turned steel, knurled along its length, with the weld seams that show it going round; dark where the tires run
            drumMat = M("DynoDrumSteel", 256, 128, (x, y) =>
            {
                float v = 118f + 26f * Hash(0, y) + 12f * Hash(x, y);
                if ((x + y) % 8 == 0 || (x - y + 1024) % 8 == 0) v -= 26f;
                float u = Mathf.Abs(x / 255f - 0.5f) * 2f;
                v *= 1f - 0.42f * Mathf.Exp(-Mathf.Pow((u - 0.80f) / 0.11f, 2f));
                if (y % 32 < 2) v -= 40f;
                return G(v, 2f);
            });
            slotMat = M("DynoSlot", 4, 4, (x, y) => G(13f));
            frameMat = M("DynoFrame", 32, 32, (x, y) => G(74f + 14f * Hash(x, y)));
            strapMat = M("DynoStrap", 8, 64, (x, y) => x == 0 || x == 7 ? new Color32(120, 62, 14, 255) : new Color32((byte)(176 + 18 * (y % 4 / 3f)), (byte)(94 + 10 * (y % 4 / 3f)), 26, 255));
        }
    }
}
