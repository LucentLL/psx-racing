using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE FALLING FLAKES AT THEIR REAL SIZE (snowcar2-1222; the owner, 12-22: snow "to be updated like rain was to
    /// smaller, more realistic"). LAB row "flakes" (World), live; PSX_FLAKES=0: the old discs.
    ///
    /// THE CAUSE. Rain went to fine lit streaks on 09-21 and 10-19; the snowfall stayed 900 billboards 10 cm wide with an
    /// 8 x 8 texture read by point - in the chase view, blurred squares whose pixels can be counted.
    ///
    /// NOW nothing is simulated. One mesh, made once, of thousands of small quads; PSX/SnowFall lays them round whatever
    /// camera draws, moves them, sizes them by their real distance and smears them by the shutter. A frame costs the
    /// processor one draw call and six vectors (the particle system: 900 particles with turbulence, every frame).
    /// <see cref="WeatherFx"/> owns it: made with its snow, gone with it, and off while the row says OLD.
    /// </summary>
    public class SnowFall : MonoBehaviour
    {
        /// <summary>The row's default. (ON once the game's own pictures of a PC138 candidate show it)</summary>
        public const bool Default = false;
        static bool on = System.Environment.GetEnvironmentVariable("PSX_FLAKES") is string v && v.Length > 0 ? v != "0" : Default;
        public static bool On { get => on; set => on = value; }

        /// <summary>Flakes in the mesh: a quarter of them in each of the four boxes. (64000 corners: 16-bit indices.)</summary>
        public const int CountPC = 16000, CountPhone = 4000;
        /// <summary>The four boxes' sides (m); each divides <see cref="Wrap"/> by a multiple of 4 (the shader's quarter speeds).</summary>
        static readonly float[] Boxes = { 8f, 16f, 40f, 80f };
        const float Wrap = 320f, Clock = 64f;

        /// <summary>Tuning, live for the tools: size, cover, the streak's strength, the shutter (s), the mean fall and wind (m/s).</summary>
        public static float Size = 1f, Cover = 1f, Streak = 1f, Shutter = 1f / 90f, Fall = 1.05f, Wind = 0.55f;
        /// <summary>A step of the camera faster than this (m/s) is a cut, not motion.</summary>
        const float CutSpeed = 120f;
        const int MaxShelters = 8;

        static readonly int OffId = Shader.PropertyToID("_SnowOff"), VelId = Shader.PropertyToID("_SnowVel"), WindId = Shader.PropertyToID("_SnowWind"),
                            LookId = Shader.PropertyToID("_SnowLook"), BoxCId = Shader.PropertyToID("_SnowShelterC"), BoxHId = Shader.PropertyToID("_SnowShelterH");

        Mesh mesh;
        Material mat;
        MeshRenderer rend;
        Vector3 off, camVel, lastCam;
        float clock, grown = 1f;
        bool haveCam;
        readonly Vector4[] boxC = new Vector4[MaxShelters], boxH = new Vector4[MaxShelters];

        /// <summary>The flakes, or null where this build has no shader or no sheet for them (then the old ones fall).</summary>
        public static SnowFall Make()
        {
            var shader = Shader.Find("PSX/SnowFall");
            var tex = Resources.Load<Texture2D>("CarSnow/SnowFlakes");
            if (shader == null || !shader.isSupported || tex == null) return null;
            var go = new GameObject("SnowFall") { layer = CarReflections.NoReflectLayer };   // every world camera, never a car's reflection
            var s = go.AddComponent<SnowFall>();
            s.mesh = BuildMesh(PlatformProfile.PC ? CountPC : CountPhone);
            s.mat = new Material(shader) { name = "SnowFall (runtime)", mainTexture = tex };
            go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            s.rend = go.AddComponent<MeshRenderer>();
            s.rend.sharedMaterial = s.mat;
            s.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.rend.receiveShadows = false;
            s.rend.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            s.rend.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            s.rend.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (Application.isPlaying && Time.timeSinceLevelLoad > 3f) s.grown = 0f;   // it starts to snow; a scene that opens in snow is full of it
            s.Step(0f, null);
            return s;
        }

        static Mesh BuildMesh(int n)
        {
            var v = new Vector3[n * 4]; var uv = new Vector4[n * 4]; var t = new ushort[n * 6];
            var rnd = new System.Random(20261222);
            int per = n / Boxes.Length;
            for (int i = 0; i < n; i++)
            {
                var p = new Vector3((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble());
                float box = Boxes[Mathf.Min(i / per, Boxes.Length - 1)], rank = (i % per + 0.5f) / per;
                for (int c = 0; c < 4; c++)
                {
                    v[i * 4 + c] = p;
                    uv[i * 4 + c] = new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? -1f : 1f, box, rank);
                }
                int a = i * 4, o = i * 6;
                t[o] = (ushort)a; t[o + 1] = (ushort)(a + 1); t[o + 2] = (ushort)(a + 2);
                t[o + 3] = (ushort)a; t[o + 4] = (ushort)(a + 2); t[o + 5] = (ushort)(a + 3);
            }
            var m = new Mesh { name = "SnowFall (runtime)", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetUVs(0, uv);
            m.SetIndices(t, MeshTopology.Triangles, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);   // it is wherever the camera is
            m.UploadMeshData(true);
            return m;
        }

        public bool Shown { get => rend != null && rend.enabled; set { if (rend != null) rend.enabled = value; } }

        /// <summary>One frame of air: carry them, read the camera's speed (<paramref name="cam"/> null: keep it), hand it all over.</summary>
        public void Step(float dt, Transform cam)
        {
            // gusts: the wind turns and swells over some seconds (deterministic in the clock, so a picture can be made again)
            float a = clock * (6.2831853f / Clock);
            var wind = new Vector3(Wind * (1f + 0.55f * Mathf.Sin(a * 3f) + 0.25f * Mathf.Sin(a * 7f + 1.3f)), -Fall, Wind * 0.8f * Mathf.Sin(a * 2f + 0.7f));
            clock = Mathf.Repeat(clock + dt, Clock);
            grown = Mathf.Min(1f, grown + dt / 4f);
            off += wind * dt;
            off = new Vector3(Mathf.Repeat(off.x, Wrap), Mathf.Repeat(off.y, Wrap), Mathf.Repeat(off.z, Wrap));
            if (cam != null)
            {
                Vector3 at = cam.position;
                if (haveCam && dt > 1e-4f)   // (a paused game keeps the last: its picture is the frame's that stopped)
                {
                    Vector3 v = (at - lastCam) / dt;
                    camVel = v.sqrMagnitude > CutSpeed * CutSpeed ? Vector3.zero : Vector3.Lerp(camVel, v, 1f - Mathf.Exp(-14f * dt));
                }
                if (!haveCam || dt > 1e-4f) lastCam = at;
                haveCam = true;
                transform.position = at;     // (its place in the transparent queue only: last, nearest)
            }
            mat.SetVector(OffId, new Vector4(off.x, off.y, off.z, clock));
            mat.SetVector(VelId, new Vector4(camVel.x, camVel.y, camVel.z, Shutter));
            mat.SetVector(WindId, new Vector4(wind.x, wind.y, wind.z, grown * Share(Seasons.Now.precipRate)));
            int n = cam != null ? WeatherShelter.Near(cam.position, 60f, boxC, boxH) : 0;
            if (n > 0) { mat.SetVectorArray(BoxCId, boxC); mat.SetVectorArray(BoxHId, boxH); }
            mat.SetVector(LookId, new Vector4(Size, Cover, Streak, n));
        }

        /// <summary>How many of them fall, by the weather's precipRate: light snow is about half of heavy.</summary>
        public static float Share(float rate) => Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(rate));

        /// <summary>Tools: the same flakes in the same place every time, for a still camera or one moving at <paramref name="vel"/>.</summary>
        public void Still(Transform cam, float seconds, Vector3 vel)
        {
            off = Vector3.zero; clock = 0f; haveCam = false; camVel = vel; grown = 1f;
            for (float s = 0f; s < seconds; s += 0.1f) Step(0.1f, null);
            Step(0f, cam);
        }

        void OnDestroy() => Free();
        /// <summary>(edit mode calls no OnDestroy on a component that never woke: WeatherFx.PreviewClear calls this)</summary>
        public void Free()
        {
            if (mat != null) { if (Application.isPlaying) Destroy(mat); else DestroyImmediate(mat); }
            if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            mat = null; mesh = null;
        }
    }
}
