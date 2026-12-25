using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE NEW DIALS IN THE COCKPIT (owner, 2026-12-24; <see cref="GaugeLook"/>, LAB row "gauges"). The same four
    /// dials with the same scales, sweeps, needle easing and bulbs as in CockpitGauges.cs; only their look is new:
    /// the print comes from GaugeLook, everything else from PSX/CabinGauge2. A bulb changed, the lights switched on, a
    /// warning lamp or a gear are numbers on a material here, so no face is printed again while driving.
    /// </summary>
    public partial class CockpitGauges
    {
        /// <summary>These dials are the new ones. Follows <see cref="GaugeLook.On"/> live (Tick).</summary>
        bool fresh;

        static readonly int NeedleId = Shader.PropertyToID("_Needle"), GearId = Shader.PropertyToID("_Gear"), LitId = Shader.PropertyToID("_Lit");
        internal static readonly int[] LampId =
        {
            Shader.PropertyToID("_Lamp0"), Shader.PropertyToID("_Lamp1"), Shader.PropertyToID("_Lamp2"), Shader.PropertyToID("_Lamp3"),
            Shader.PropertyToID("_Lamp4"), Shader.PropertyToID("_Lamp5"), Shader.PropertyToID("_Lamp6"),
        };
        /// <summary>How bright each lamp's bulb is now: it warms up and dies away, it does not switch.</summary>
        readonly float[] lampNow = new float[WarningLamps.Count];
        bool lampsPrinted;
        GaugeLook.LaunchMark launch;

        /// <summary>The big print's width: the closest cockpit camera shows a dial about 600 pixels wide at 3840 x 2160.</summary>
        static int NewBigPx => Application.isMobilePlatform || Screen.height < 1200 && !Application.isEditor ? 512 : 1024;

        void AddNew(string key, Renderer r, bool flipU, CockpitModel.GaugeDef def)
        {
            var sh = Shader.Find("PSX/CabinGauge2");
            if (sh == null || r == null) return;
            var d = new Dial { key = key, rend = r, flipU = flipU, def = def };
            d.mat = new Material(sh) { name = "Gauge_" + key, hideFlags = HideFlags.HideAndDontSave };
            CarDots.CabinMark(d.mat);
            d.mat.SetFloat("_FlipU", flipU ? 1f : 0f);
            bool big = key == "tach" || key == "speed";
            d.mat.SetVector(NeedleId, big ? new Vector4(0f, 0.86f, 0.24f, 0.030f) : new Vector4(0f, 0.82f, 0.26f, 0.055f));
            d.mat.SetVector("_Pin", big ? new Vector4(0.128f, 0.30f, 0f, 0f) : new Vector4(0.20f, 0.35f, 0f, 0f));
            d.mat.SetFloat(GearId, key == "tach" ? 0f : -1f);
            d.mat.SetFloat("_Lamps", 0f);
            if (def != null)
            {
                Vector3 n = def.normal.sqrMagnitude > 0.5f ? def.normal.normalized : Vector3.back;
                Vector3 v = Vector3.ProjectOnPlane(Vector3.up, n).normalized, u = Vector3.Cross(n, v);
                float w = Mathf.Max(def.radius, 1e-3f) * 2f;
                d.mat.SetVector("_AxisU", u * (w * (def.uRight < 0 ? -1f : 1f)));
                d.mat.SetVector("_AxisV", v * (w * (def.vUp < 0 ? -1f : 1f)));
                d.mat.SetVector("_AxisN", n);
            }
            r.sharedMaterial = d.mat;
            dials[key] = d;
        }

        /// <summary>The other look, now: new materials on the same four discs, everything drawn again from the car.</summary>
        void Reskin(CarController car)
        {
            var was = new System.Collections.Generic.List<Dial>(dials.Values);
            Destroy();
            foreach (var d in was) Add(d.key, d.rend, d.flipU, d.def);
            launch = default;
            tachMax = 0f; lampMask = -1; lastGlow = -1f; lastGear = int.MinValue;
            Refresh(car);
        }

        /// <summary>One dial's print, a face per scale.</summary>
        static Texture2D FaceOf(string key, float max, float red, float top, bool miles, bool lamps, int big)
        {
            switch (key)
            {
                case "tach": return GaugeLook.Cached(TachKey(max, red, lamps), big, f => GaugeLook.Tach(f, max, red, lamps));
                case "speed": return GaugeLook.Cached("speed " + top + (miles ? " mph" : " kmh"), big, f => GaugeLook.Speed(f, top, miles));
                case "temp": return GaugeLook.Cached("temp", big / 2, f => GaugeLook.Small(f, "C", "H", EngineTemp.RedFrac, WarningLamps.Lamp.Temp));
                default: return GaugeLook.Cached("fuel", big / 2, f => GaugeLook.Small(f, "E", "F", -1f, WarningLamps.Lamp.Fuel));
            }
        }
        static string TachKey(float max, float red, bool lamps) => "tach " + max + " " + red + (lamps ? " lamps" : "");

        static (float max, float red, float top, bool miles, bool lamps, int big) ahead;
        static string aheadKey;

        /// <summary>The cockpit's four faces for this car, printed before anybody asks for the cockpit: the cluster over the road
        /// calls this every frame, and the first call of a race comes before its first picture, behind the loading screen. After
        /// that it is a comparison, until the car's scales, the units or the lamps change - which happens in a menu. The numbers
        /// are Refresh's own.</summary>
        public static void PrintAhead(CarController car)
        {
            if (car == null || !GaugeLook.On) return;
            float max = TachMaxFor(car.revLimitRPM);
            var now = (max, Mathf.Clamp01(car.redlineRPM / max), SpeedMaxFor(Mathf.Max(car.BuildTopSpeedMps, car.ReachableTopSpeedMps) * 3.6f, SpeedUnits.Mph),
                       SpeedUnits.Mph, WarningLamps.On, NewBigPx);
            if (aheadKey != null && now.Equals(ahead) && GaugeLook.Holds(aheadKey, now.Item6)) return;
            ahead = now; aheadKey = TachKey(ahead.max, ahead.red, ahead.lamps);
            foreach (var key in DialKeys) FaceOf(key, ahead.max, ahead.red, ahead.top, ahead.miles, ahead.lamps, ahead.big);
        }
        static readonly string[] DialKeys = { "tach", "speed", "temp", "fuel" };

        /// <summary>The faces for the scales Refresh has just set: printed only if no car has had them before.</summary>
        void PrintNew()
        {
            bool lit = ClusterBulbs.Backlit;
            int big = NewBigPx;
            foreach (var d in dials.Values)
            {
                bool lamps = WarningLamps.On;
                d.face = FaceOf(d.key, tachMax, redFrom, speedMax, mph, lamps, big);
                d.mat.SetTexture("_FaceTex", d.face);
                d.mat.SetColor("_InkColor", ClusterBulbs.Lit);
                d.mat.SetColor("_SecondColor", lit ? ClusterBulbs.Dim : (Color)Orange);   // the other unit: orange print by day, the bulb at night
                d.mat.SetColor("_RedColor", ClusterBulbs.Red);
                d.mat.SetColor("_FaceColor", ClusterBulbs.Face);
                d.mat.SetColor("_NeedleColor", ClusterBulbs.Needle);
                d.mat.SetFloat(LitId, lit ? 1f : 0f);
                if (d.key == "tach") { lampsPrinted = lamps; d.mat.SetFloat("_Lamps", lamps ? 1f : 0f); for (int i = 0; i < LampId.Length; i++) SetLamp(d.mat, i); }
            }
        }

        void SetLamp(Material m, int i) =>
            m.SetVector(LampId[i], new Vector4(GaugeLook.CabinLamp[i].x, GaugeLook.CabinLamp[i].y, WarningLamps.IsAmber((WarningLamps.Lamp)i) ? 1f : 0f, lampNow[i]));

        void TickNew(float dt, CarController car, FuelTank tank, EngineTemp temp, bool dead)
        {
            var tach = Get("tach");
            if (tach == null) return;
            if (lampsPrinted != WarningLamps.On) PrintNew();
            int m = WarningLamps.On && !dead ? WarningLamps.Mask(car, temp, tank) : 0;
            for (int i = 0; i < WarningLamps.Count; i++)
            {
                float want = WarningLamps.LitIn(m, (WarningLamps.Lamp)i) ? 1f : 0f;
                if (lampNow[i] == want) continue;
                lampNow[i] = BulbStep(lampNow[i], want, dt);
                SetLamp(tach.mat, i);
            }
            launch.Step(tach.mat, Mathf.Max(1f, tachMax), dt);
            int gear = dead || car == null ? 99 : car.currentGear;
            if (gear != lastGear) { lastGear = gear; tach.mat.SetFloat(GearId, GaugeLook.GearBits(gear)); }
        }

        /// <summary>A small filament bulb: about a tenth of a second to come up, a little more to go out.</summary>
        internal static float BulbStep(float now, float want, float dt)
        {
            if (dt <= 0f) return want;
            now = Mathf.Lerp(now, want, 1f - Mathf.Exp(-dt / (want > now ? 0.05f : 0.08f)));
            return Mathf.Abs(now - want) < 0.01f ? want : now;
        }
    }
}
