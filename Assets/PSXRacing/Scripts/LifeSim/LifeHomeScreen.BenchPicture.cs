using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// INSPECT's picture field (pc149; owner 2026-12-30, slides 3 and 4 of "PC148B"): what stands in it for a system and a
    /// part. A car shows only what is really modelled for it: its own engine or one of the same family (and the words say
    /// which), its own running gear. Everything else keeps the drawing over the car, with one line that says why.
    /// </summary>
    public static class BenchPicture
    {
        /// <summary>LAB row "inspectpicture". Off: the drawing, as before.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_INSPECT_PICTURE") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>The player's pick on the page, for as long as the game runs.</summary>
        public static bool Drawing;

        /// <summary>A part of the inspection, as it is modelled: what is lit, in words, and the pieces ("RG_Hub_*": every corner's).
        /// Words say what is SEEN: a head gasket is not, the head on it is.</summary>
        public static readonly Dictionary<string, (string words, string[] pieces)> Parts = new Dictionary<string, (string, string[])>
        {
            // the engine
            ["plugs"] = ("PLUG LEADS AND COILS", new[] { "Eng_PlugLeads", "Eng_Ignition" }),
            ["headgasket"] = ("CYLINDER HEAD, THE GASKET UNDER IT", new[] { "Eng_Head" }),
            ["throttle"] = ("THROTTLE BODY", new[] { "Eng_ThrottleBody" }),
            ["intake"] = ("INTAKE MANIFOLD", new[] { "Eng_Intake" }),
            ["timing"] = ("TIMING COVER", new[] { "Eng_TimingCover" }),
            ["valvecover"] = ("VALVE COVER", new[] { "Eng_ValveCover", "Eng_OilFiller" }),
            ["oilpan"] = ("OIL PAN", new[] { "Eng_OilPan", "Eng_SumpPressing" }),
            ["sensors"] = ("SENSORS AND WIRING", new[] { "Eng_CamSensor", "Eng_O2Sensor", "Eng_Harness" }),
            ["battery"] = ("BATTERY AND ALTERNATOR", new[] { "Bay_Battery", "Eng_Alternator" }),
            // the transmission
            ["transpan"] = ("GEARBOX", new[] { "Eng_Gearbox_Inline", "Eng_Gearbox_Transaxle" }),
            ["clutch"] = ("GEARBOX, THE CLUTCH IN ITS BELL", new[] { "Eng_Gearbox_Inline", "Eng_Gearbox_Transaxle" }),
            ["mounts"] = ("ENGINE MOUNTS", new[] { "Eng_Mounts" }),
            // the cooling
            ["radcore"] = ("RADIATOR", new[] { "Bay_Radiator" }),
            ["fan"] = ("FAN", new[] { "Bay_Fan", "Bay_Fan_Clutch" }),
            ["hoses"] = ("COOLANT HOSES", new[] { "Eng_Hoses", "Eng_Thermostat", "Bay_CoolantLine" }),
            ["waterpump"] = ("WATER PUMP", new[] { "Eng_WaterPump" }),
            ["overflow"] = ("OVERFLOW TANK", new[] { "Bay_Overflow" }),
            // the driveline
            ["propshaft"] = ("PROP SHAFT", new[] { "RG_Propshaft", "RG_PropshaftFront", "RG_CenterBearing", "RG_SlipYoke", "RG_GearboxFlange", "RG_PinionFlange" }),
            ["diff"] = ("DIFFERENTIAL", new[] { "RG_Diff" }),
            ["cvboots"] = ("CV BOOTS", new[] { "RG_CVBoot_*" }),
            // the steering
            ["tierods"] = ("TIE RODS", new[] { "RG_TieRod_*" }),
            ["pslines"] = ("STEERING PUMP AND RACK", new[] { "Eng_PSPump", "RG_Rack", "RG_RackBar" }),
            ["rackboots"] = ("RACK BOOTS", new[] { "RG_RackBoot_*" }),
            // the suspension
            ["struts"] = ("STRUTS", new[] { "RG_StrutBody_*", "RG_StrutRod_*" }),
            ["controlarms"] = ("CONTROL ARMS", new[] { "RG_LowerArm_*", "RG_TensionRod_*", "RG_UpperLinkA_*", "RG_UpperLinkB_*", "RG_ToeLink_*" }),
            ["balljoints"] = ("KNUCKLES, THE BALL JOINTS ON THEM", new[] { "RG_Knuckle_*" }),
            ["springs"] = ("SPRINGS", new[] { "RG_Spring_*" }),
            ["endlinks"] = ("SWAY BARS AND END LINKS", new[] { "RG_EndLink_*", "RG_SwayBar_*" }),
            // wheels and brakes ("+": looked at, nothing lit)
            ["tires"] = ("TIRE", new[] { "+wheel" }),
            ["rims"] = ("RIM", new[] { "+wheel" }),
            ["pads"] = ("CALIPERS, THE PADS IN THEM", new[] { "RG_Caliper_*" }),
            ["rotors"] = ("BRAKE DISCS", new[] { "RG_Hub_*" }),
            ["bearings"] = ("HUBS, THE BEARINGS IN THEM", new[] { "RG_Hub_*", "RG_Knuckle_*" }),
            // the body
            ["exhaust"] = ("EXHAUST", new[] { "RG_Exhaust", "RG_MidPipe", "RG_Muffler", "RG_ExhaustMounts" }),
        };

        /// <summary>The picture for this system and part of this car, None = the drawing.</summary>
        /// <param name="note">A line for the picture (out of the car, how near the engine is to his), or why there is only the drawing.</param>
        /// <param name="gear">Is there running gear for this shell (the viewer's word: it needs the game running).</param>
        public static CarViewer.InspectView For(Inspection.Comp comp, string part, CarSpec spec, CarModelDef def, bool gear, out string where, out string note)
        {
            where = note = null;
            if (spec == null || def == null) return CarViewer.InspectView.None;
            switch (comp)
            {
                case Inspection.Comp.Wheels: return CarViewer.InspectView.Wheels;
                case Inspection.Comp.Body:
                    return gear && (part == "exhaust" || part == "framerails") ? CarViewer.InspectView.Under : CarViewer.InspectView.Body;
                case Inspection.Comp.Suspension: case Inspection.Comp.Steering: case Inspection.Comp.Driveline:
                    if (gear) return CarViewer.InspectView.Under;
                    note = "NO MODEL OF THESE PARTS FOR THIS CAR YET";
                    return CarViewer.InspectView.None;
            }
            // engine, cooling, transmission: the engine it really has
            var choice = EngineLibrary.Choose(spec, CarParts.PartsDef(def) ?? def);
            var near = EngineReal.LikenessOf(spec, choice);
            if (near == EngineReal.Likeness.None || near == EngineReal.Likeness.Layout && !EngineReal.ShowLayout)
            {
                note = "NO MODEL OF THIS ENGINE YET";
                return CarViewer.InspectView.None;
            }
            string shape = EngineLibrary.ShapeWords(choice.key);
            if (near == EngineReal.Likeness.Family) note = "SAME ENGINE FAMILY, NOT YOUR EXACT ONE";
            else if (near == EngineReal.Likeness.Layout) note = "STAND-IN: " + (shape.StartsWith("I") ? "AN " : "A ") + shape + ", NOT THIS CAR'S ENGINE";
            if (gear && near != EngineReal.Likeness.Layout && (part == "oilpan" || part == "transpan" || part == "clutch" || part == "mounts" || comp == Inspection.Comp.Transmission))
                return CarViewer.InspectView.Under;
            if (CarViewer.HasBay(def)) return CarViewer.InspectView.Bay;
            where = "OUT OF THE CAR";
            return CarViewer.InspectView.Engine;
        }

        /// <summary>What to light, for the viewer (null: nothing).</summary>
        public static string[] Pieces(Inspection.Comp comp, string part)
        {
            if (!string.IsNullOrEmpty(part) && Parts.TryGetValue(part, out var p))
                return comp == Inspection.Comp.Cooling ? With(p.pieces, "+cooling") : p.pieces;
            return comp == Inspection.Comp.Cooling ? new[] { "+cooling" } : null;
        }

        static string[] With(string[] a, string more)
        {
            var b = new string[a.Length + 1];
            a.CopyTo(b, 0); b[a.Length] = more;
            return b;
        }
    }

    public partial class LifeHomeScreen
    {
        /// <summary>The line at the picture's foot, and what it says when the lit part turns out not to be on this model.</summary>
        Text benchPicWords;
        string benchPicMissing;

        const float PicLineH = 24f, PicPad = 8f;

        /// <summary>The picture field of the inspection: the real parts, or the drawing over the car, and one button from the one to
        /// the other.</summary>
        void DrawBenchPicture(RectTransform panel, float w, float h, OwnedCar car)
        {
            benchPicWords = null; benchPicMissing = null;
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            var def = BenchPicture.On && spec != null ? Paint.DefFor(spec) : null;
            var sub = BenchSub();
            string part = sub != null ? sub.key : "";
            string where = null, note = null;
            var v = def != null ? BenchPicture.For(inspectComp, part, spec, def, InspectionGear.HasParts(def), out where, out note) : CarViewer.InspectView.None;
            bool can = v != CarViewer.InspectView.None, real = can && !BenchPicture.Drawing;
            string words = null;
            if (real)
            {
                bool off = inspectWheelsOff || car.noWheels;
                var pieces = BenchPicture.Pieces(inspectComp, part);
                Viewer.ShowInspect(car, spec, v, pieces, off, w / h);
                if (Viewer.Shown != null) Viewer.AttachTo(panel);
                if (BenchPicture.Parts.TryGetValue(part, out var p)) words = p.words;
                if (v == CarViewer.InspectView.Wheels && !off && (part == "pads" || part == "rotors" || part == "bearings"))
                    words = "TAKE THE WHEELS OFF TO SEE THEM";
                else if (words != null && pieces != null) benchPicMissing = words + ": NOT ON THIS MODEL";
                if (where != null) words = words != null ? words + "  ·  " + where : where;
            }
            else
            {
                DrawChassis(panel, w, h, inspectComp, car);
                if (can) note = null;     // (his own choice: nothing to explain)
            }
            if (def == null) return;      // the row is off: the page as it was

            float btnW = 104f, btnH = 28f, left = -w * 0.5f + PicPad;
            if (note != null)
            {
                float nw = w - 2f * PicPad - (can ? btnW + 6f : 0f);
                PicStrip(panel, 0f, Mathf.Min(nw, EvTextW(note, 20, false)) + 2f * PicPad);
                EvLine(note, 20, left, 0f, nw, PicLineH, EvSilver, TextAnchor.MiddleLeft, false, panel, 1f);
            }
            if (words != null)
            {
                float ww = w - 2f * PicPad;
                PicStrip(panel, h - PicLineH, Mathf.Min(ww, EvTextW(words, 20, true)) + 2f * PicPad);
                benchPicWords = EvLine(words, 20, left, -(h - PicLineH), ww, PicLineH, PicAmber, TextAnchor.MiddleLeft, true, panel, 1f);
            }
            if (can)
            {
                string cap = real ? "DRAWING" : "PICTURE";
                MenuKit.Button(panel, cap, new Vector2(1f, 1f), new Vector2(-2f, -2f), new Vector2(btnW, btnH), () =>
                {
                    BenchPicture.Drawing = real;
                    focusAfterRebuild = real ? "PICTURE" : "DRAWING";
                    Rebuild();
                }, 15);
            }
        }

        static readonly Color PicAmber = new Color(1f, 0.76f, 0.28f, 1f);

        /// <summary>A dark ground under a line in the picture, as wide as its words.</summary>
        static void PicStrip(RectTransform panel, float down, float w)
        {
            var r = MenuKit.Rect(panel, "PicStrip", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -down), new Vector2(w, PicLineH), new Color(0f, 0f, 0f, 0.62f));
            r.GetComponent<Image>().raycastTarget = false;
        }

        /// <summary>A frame of the page (Update): the pad and the keys on the picture; and the foot line, when what should be lit is not
        /// on this model.</summary>
        void BenchPictureTick()
        {
            viewer.InspectKeys(Time.unscaledDeltaTime);
            if (benchPicMissing == null || benchPicWords == null || !viewer.LitSettled) return;
            if (viewer.LitCount == 0 && viewer.LitAsked) benchPicWords.text = benchPicMissing;
            benchPicMissing = null;
        }
    }
}
