using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (snowcar-1222) This car's own snow (<see cref="CarSnow.State"/>) onto its paint renderers, beside the wind and
    /// the gloss CarLights already writes there: every car, the player's, a rival's, the traffic. Nothing at all
    /// unless it snows with the LAB row "carsnow" on NEW; the property block is written only when the snow has
    /// changed by a visible step.
    /// </summary>
    public partial class CarLights
    {
        [System.NonSerialized] CarSnow.State snow;
        [System.NonSerialized] EngineTemp snowTemp;
        [System.NonSerialized] bool snowTempAsked, snowWrote;
        [System.NonSerialized] float snowLevelSet = -1f, snowHeatSet = -1f, snowWipeSet = -1f, snowAcc;
        [System.NonSerialized] Renderer snowRenderer;
        static MaterialPropertyBlock snowBlock;

        /// <summary>What has settled on this car, 0..1 (the cockpit's glass, the tools).</summary>
        public float SnowLevel => snow.level;
        public float SnowHeat => snow.heat;

        void UpdateSnow(float dt)
        {
            if (!CarSnow.Active)
            {
                snow.started = false;
                snowWrote = false;
                return;
            }
            // five times a second is plenty for snow (and the roof test below walks the scene's shelters)
            snowAcc += dt;
            if (snow.started && snowWrote && snowAcc < 0.2f && snowRenderer == spillRenderer) return;
            dt = snowAcc;
            snowAcc = 0f;
            bool engineOn = !Dark;
            float airC = Seasons.Now.airC;
            if (!snowTempAsked) { snowTempAsked = true; snowTemp = GetComponent<EngineTemp>(); }
            if (!snow.started)
            {
                // a room's car is bare; a racer swept and dusted; the street's anything from driven to stood outside
                float h = Mathf.Repeat(Mathf.Sin((GetHashCode() & 0xffff) * 0.78233f) * 4375.85453f, 1f);
                snowAcc = 0.2f * h;   // (a field of cars does not tick in one frame)
                bool room = WeatherShelter.ContainsRoom(transform.position + Vector3.up * 0.5f);
                snow.Start(room ? 0f : car != null ? Mathf.Lerp(0.20f, 0.34f, h) : Mathf.Lerp(0.22f, 0.75f, h),
                           snowTemp != null ? HeatOf(snowTemp.celsius) : car != null ? 0.35f : 0.8f);
            }
            // under a roof nothing lands on THIS car, wherever the camera is
            float fall = CarSnow.Fall > 0f && !WeatherShelter.Contains(transform.position + Vector3.up * 2.2f) ? CarSnow.Fall : 0f;
            float heat = !engineOn ? -1f : snowTemp != null ? HeatOf(snowTemp.celsius) : 1f;
            snow.Tick(dt, fall, windVel.magnitude, airC, heat);
            float wipe = engineOn ? 1f : 0f;
            if (snowWrote && snowRenderer == spillRenderer && Mathf.Abs(snow.level - snowLevelSet) < 0.006f
                && Mathf.Abs(snow.heat - snowHeatSet) < 0.02f && Mathf.Abs(wipe - snowWipeSet) < 0.01f) return;
            WriteSnow(wipe);
        }

        /// <summary>The coolant's Celsius as the bonnet's heat: nothing at 25, all of it at 85.</summary>
        static float HeatOf(float celsius) => Mathf.InverseLerp(25f, 85f, celsius);

        void WriteSnow(float wipe)
        {
            snowWrote = true;
            snowRenderer = spillRenderer;
            snowLevelSet = snow.level; snowHeatSet = snow.heat; snowWipeSet = wipe;
            if (snowBlock == null) snowBlock = new MaterialPropertyBlock();
            var def = Def;
            string eng = car != null && car.activeSpec != null ? car.activeSpec.EnginePos : "F";
            for (int i = 0; i < paintRends.Count; i++)
            {
                var r = paintRends[i];
                if (r == null) continue;
                Vector4 g = CarSnow.ShellOf(def, r.transform.lossyScale, eng);
                r.GetPropertyBlock(snowBlock);
                snowBlock.SetVector(CarSnow.StateId, new Vector4(snow.level, snow.heat, g.w, 1f));
                snowBlock.SetVector(CarSnow.GlassId, new Vector4(g.x, g.y, g.z, wipe));
                r.SetPropertyBlock(snowBlock);
            }
        }

        /// <summary>For the shot tools (edit mode runs no LateUpdate): this car with <paramref name="level"/> settled,
        /// its engine at <paramref name="heat"/>, wipers running or not.</summary>
        public void PreviewSnow(float level, float heat, bool wipers)
        {
            if (paintRends.Count == 0) PaintGloss.Collect(transform, paintRends);
            snow.Start(level, heat);
            WriteSnow(wipers ? 1f : 0f);
        }
    }
}
