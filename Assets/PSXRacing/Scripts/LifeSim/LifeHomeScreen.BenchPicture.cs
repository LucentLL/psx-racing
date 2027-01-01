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
            ["plugs"] = ("PLUG WIRES AND COILS", new[] { "Eng_PlugLeads", "Eng_Ignition" }),
            ["headgasket"] = ("CYLINDER HEAD, THE GASKET UNDER IT", new[] { "Eng_Head" }),
            ["throttle"] = ("THROTTLE BODY", new[] { "Eng_ThrottleBody" }),
            ["intake"] = ("INTAKE MANIFOLD", new[] { "Eng_Intake" }),
            ["timing"] = ("TIMING COVER", new[] { "Eng_TimingCover" }),
            ["valvecover"] = ("VALVE COVER", new[] { "Eng_ValveCover", "Eng_OilFiller" }),
            ["oilpan"] = ("OIL PAN", new[] { "Eng_OilPan", "Eng_SumpPressing" }),
            ["sensors"] = ("SENSORS AND WIRING", new[] { "Eng_CamSensor", "Eng_O2Sensor", "Eng_Harness" }),
            ["battery"] = ("BATTERY AND ALTERNATOR", new[] { "Bay_Battery", "Eng_Alternator" }),
            // the transmission
            ["transpan"] = ("TRANSMISSION", new[] { "Eng_Gearbox_Inline", "Eng_Gearbox_Transaxle" }),
            ["clutch"] = ("TRANSMISSION, CLUTCH INSIDE", new[] { "Eng_Gearbox_Inline", "Eng_Gearbox_Transaxle" }),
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
            ["cvboots"] = ("CV BOOTS", new[] { "RG_CVBoot_*", "+corner" }),
            // the steering
            ["tierods"] = ("TIE RODS", new[] { "RG_TieRod_*", "+corner" }),
            ["pslines"] = ("STEERING PUMP AND RACK", new[] { "Eng_PSPump", "RG_Rack", "RG_RackBar" }),
            ["rackboots"] = ("RACK BOOTS", new[] { "RG_RackBoot_*" }),
            // the suspension
            ["struts"] = ("STRUTS", new[] { "RG_StrutBody_*", "RG_StrutRod_*", "+corner" }),
            ["controlarms"] = ("CONTROL ARMS", new[] { "RG_LowerArm_*", "RG_TensionRod_*", "RG_UpperLinkA_*", "RG_UpperLinkB_*", "RG_ToeLink_*" }),
            ["balljoints"] = ("KNUCKLES, THE BALL JOINTS ON THEM", new[] { "RG_Knuckle_*", "+corner" }),
            ["springs"] = ("SPRINGS", new[] { "RG_Spring_*", "+corner" }),
            ["endlinks"] = ("SWAY BARS AND END LINKS", new[] { "RG_EndLink_*", "RG_SwayBar_*", "+corner" }),
            // wheels and brakes ("+": where to look, nothing lit; "+corner": all of them are lit, one is looked at)
            ["tires"] = ("TIRE", new[] { "+wheel" }),
            ["rims"] = ("RIM", new[] { "+wheel" }),
            ["pads"] = ("CALIPERS, THE PADS IN THEM", new[] { "RG_Caliper_*" }),
            ["rotors"] = ("BRAKE DISCS", new[] { "RG_Hub_*" }),
            ["bearings"] = ("HUBS, THE BEARINGS IN THEM", new[] { "RG_Hub_*", "RG_Knuckle_*" }),
            // the body
            ["exhaust"] = ("EXHAUST", new[] { "RG_Exhaust", "RG_MidPipe", "RG_Muffler", "RG_ExhaustMounts" }),
        };

        /// <summary>On this engine the part cannot be seen from anywhere: what lies over it is lit, and the words say so.</summary>
        public static readonly Dictionary<string, (string words, string[] pieces)> Covered = new Dictionary<string, (string, string[])>
        {
            [EngineReal.I4FR + "/plugs"] = ("COILS AND PLUGS, UNDER THIS COVER", new[] { "Eng_ValveCover" }),
            [EngineReal.I6FR + "/waterpump"] = ("WATER PUMP, UNDER THE TIMING COVER", new[] { "Eng_TimingCover", "+pump" }),
            [EngineReal.I6FR + "/plugs"] = ("COILS AND PLUGS, UNDER THIS COVER", new[] { "Eng_ValveCover" }),
        };

        /// <summary>Parts nobody sees over an open hood (measured on the finished models, InspectPictureShots.Parts: under two thousandths of
        /// the picture): they are shown on the engine out of the car. "engine/part": on that engine only.</summary>
        public static readonly HashSet<string> NotFromAbove = new HashSet<string>
        { "headgasket", "oilpan", "transpan", "clutch", "mounts", "waterpump", EngineReal.I4FR + "/throttle", EngineReal.I4FF + "/fan" };

        /// <summary>The part on this engine (the asset's key, null: any).</summary>
        static bool PartOf(string part, string engine, out (string words, string[] pieces) p)
        {
            p = default;
            if (string.IsNullOrEmpty(part)) return false;
            return engine != null && Covered.TryGetValue(engine + "/" + part, out p) || Parts.TryGetValue(part, out p);
        }
        public static string WordsOf(string part, string engine) => PartOf(part, engine, out var p) ? p.words : null;

        /// <summary>The asset of the engine this car would show.</summary>
        public static string EngineOf(CarSpec spec, CarModelDef def) =>
            spec == null || def == null ? null : EngineReal.Engine(EngineLibrary.Choose(spec, CarParts.PartsDef(def) ?? def));

        /// <summary>The picture for this system and part of this car, None = the drawing.</summary>
        /// <param name="note">A line for the picture (out of the car, how near the engine is to his), or why there is only the drawing.</param>
        /// <param name="gear">Is there running gear for this shell (the viewer's word: it needs the game running).</param>
        public static CarViewer.InspectView For(Inspection.Comp comp, string part, CarSpec spec, CarModelDef def, bool gear, out string where, out string note, bool wheelsOff = false)
        {
            where = note = null;
            if (spec == null || def == null) return CarViewer.InspectView.None;
            switch (comp)
            {
                case Inspection.Comp.Wheels: return CarViewer.InspectView.Wheels;
                case Inspection.Comp.Body:
                    // (no shell has rails that can be lit, and only a car with running gear an exhaust: the drawing has both for every
                    // car; a picture of the car from the front said nothing about either)
                    if (part == "framerails") { note = "THE RAILS IN AMBER, FROM ABOVE"; return CarViewer.InspectView.None; }
                    if (part == "exhaust" && !gear) { note = "THE EXHAUST IN AMBER, FROM ABOVE"; return CarViewer.InspectView.None; }
                    return part == "exhaust" ? CarViewer.InspectView.Under : CarViewer.InspectView.Body;
                case Inspection.Comp.Suspension: case Inspection.Comp.Steering: case Inspection.Comp.Driveline:
                    // (a wheel is off: the strut and its spring stand free in the arch)
                    if (gear) return wheelsOff && (part == "struts" || part == "springs") ? CarViewer.InspectView.Wheels : CarViewer.InspectView.Under;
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
            if (CarViewer.HasBay(def) && comp != Inspection.Comp.Transmission && !NotFromAbove.Contains(part) &&
                !NotFromAbove.Contains(EngineReal.Engine(choice) + "/" + part)) return CarViewer.InspectView.Bay;
            where = "OUT OF THE CAR";
            return CarViewer.InspectView.Engine;
        }

        /// <summary>What to light, for the viewer (null: nothing).</summary>
        public static string[] Pieces(Inspection.Comp comp, string part, string engine = null)
        {
            if (PartOf(part, engine, out var p))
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
        /// <summary>The line under the picture, and what it says when the lit part turns out not to be on this model.</summary>
        Text benchPicWords;
        string benchPicMissing;
        float benchPicW;

        /// <summary>The picture fills the page (a press on it, or its button LARGER); BACK or SMALLER is the page again.</summary>
        bool benchPicBig;

        bool PictureBack()
        {
            if (!benchPicBig || tab != "inspect") return false;
            PictureSize(false);
            return true;
        }

        void PictureSize(bool big)
        {
            benchPicBig = big;
            focusAfterRebuild = big ? "SMALLER" : "LARGER";
            Rebuild();
        }

        /// <summary>The page with nothing but the picture: the part's name on top, and how it is turned. False: this part has only a drawing.</summary>
        bool BuildPicturePage(OwnedCar car)
        {
            if (!benchPicBig) return false;
            var spec = CarCatalog.Get(car.specId);
            var def = BenchPicture.On && spec != null ? Paint.DefFor(spec) : null;
            var sub = BenchSub();
            if (def == null || BenchPicture.Drawing ||
                BenchPicture.For(inspectComp, sub != null ? sub.key : "", spec, def, InspectionGear.HasParts(def), out _, out _) == CarViewer.InspectView.None)
            { benchPicBig = false; return false; }
            StripName("INSPECT");
            const float titleH = 32f;
            float y = -6f, W = ColW, h = BodyH - 6f - titleH - 4f - 8f;
            string how = Application.isMobilePlatform || MenuKit.DesignHeight < 700f ? "DRAG TO TURN, PINCH TO ZOOM"
                       : UnityEngine.InputSystem.Gamepad.current != null ? "RIGHT STICK TURNS, TRIGGERS ZOOM" : "DRAG TO TURN, WHEEL TO ZOOM";
            float hw = Mathf.Min(W * 0.45f, Mathf.Ceil(EvTextW(how, 20, false)) + 6f);
            EvLine(how, 20, ColR - hw, y, hw, titleH, EvSilver, TextAnchor.MiddleRight, false, null, 1f);
            EvLine(sub != null ? sub.label : Inspection.Name(inspectComp), 28, ColL, y, W - hw - 20f, titleH, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 1f);
            var panel = MenuKit.Rect(body, "PictureLarge", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y - titleH - 4f), new Vector2(W, h), new Color(0f, 0f, 0f, 0.55f));
            DrawBenchPicture(panel, W, h, car);
            return true;
        }

        const float PicLineH = 24f, PicPad = 8f, PicBtnH = 30f, PicBtnW = 104f, PicCol = PicBtnW + 6f;

        /// <summary>How wide the field wants to be for its height: the picture, and the column of its two buttons.</summary>
        static float PictureW(float h) => (h - PicLineH) * 2.9f + PicCol;

        /// <summary>
        /// The picture field of the inspection: the real parts, or the drawing over the car, and one button from the one to
        /// the other. NOTHING IS WRITTEN OVER THE PICTURE (owner's slide 4, 2026-12-31: DRAWING, LARGER and the yellow line stood there
        /// in shreds, cut along the graphics card's own squares of 16 pixels; every other word of the page was whole). The picture is
        /// drawn anew every frame, and what lay over it was drawn last of all: the words have a line under it now, the buttons a
        /// column beside it, on plain ground like the rest of the page.
        /// </summary>
        void DrawBenchPicture(RectTransform panel, float w, float h, OwnedCar car)
        {
            benchPicWords = null; benchPicMissing = null;
            RectTransform Field(string name, float fw, float fh) =>
                MenuKit.Rect(panel, name, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(fw, fh));
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            var def = BenchPicture.On && spec != null ? Paint.DefFor(spec) : null;
            var sub = BenchSub();
            string part = sub != null ? sub.key : "";
            string where = null, note = null;
            var v = def != null ? BenchPicture.For(inspectComp, part, spec, def, InspectionGear.HasParts(def), out where, out note, inspectWheelsOff || car.noWheels) : CarViewer.InspectView.None;
            bool can = v != CarViewer.InspectView.None, real = can && !BenchPicture.Drawing;
            string words = null;
            if (real)
            {
                bool off = inspectWheelsOff || car.noWheels;
                string engine = BenchPicture.EngineOf(spec, def);
                var pieces = v == CarViewer.InspectView.Body ? null : BenchPicture.Pieces(inspectComp, part, engine);    // (the whole car: nothing is lit)
                float pw = w - PicCol, ph = h - PicLineH;
                Viewer.CarUp = StandsOn(car);
                Viewer.ShowInspect(car, spec, v, pieces, off, pw / ph);
                if (Viewer.Shown != null)
                {
                    var hand = Viewer.AttachTo(Field("PicLive", pw, ph)).GetComponent<InspectHand>();
                    if (hand != null && !benchPicBig) hand.pressed = () => PictureSize(true);
                }
                words = pieces == null ? null : BenchPicture.WordsOf(part, engine);
                if (v == CarViewer.InspectView.Wheels && !off && (part == "pads" || part == "rotors" || part == "bearings"))
                    words = "TAKE THE WHEELS OFF TO SEE THEM";
                else if (v == CarViewer.InspectView.Wheels && CarViewer.OwnBrakes(def)) { }     // (they are on its own walls: seen, not lit)
                else if (words != null && pieces != null) benchPicMissing = words + ": NOT ON THIS MODEL";
                if (where != null) words = words != null ? words + "  ·  " + where : where;
            }
            else
            {
                if (can) note = null;     // (his own choice: nothing to explain)
                float dw = def != null && can ? w - PicCol : w, dh = def != null && note != null ? h - PicLineH : h;
                DrawChassis(dw == w && dh == h ? panel : Field("PicDrawing", dw, dh), dw, dh, inspectComp, car, part);
            }
            if (def == null) return;      // the row is off: the page as it was

            float btnW = PicBtnW, btnH = PicBtnH - 2f, left = -w * 0.5f + PicPad, room = w - 2f * PicPad, down = -(h - PicLineH);
            if (note != null)
            {
                // (what the engine in the picture is: at the right of the line, as long as the part's name leaves it room)
                float nw = room - (words != null ? Mathf.Min(room * 0.6f, EvTextW(words, 20, true)) + 18f : 0f);
                string n = note.StartsWith("SAME ENGINE FAMILY") ? EvFit(nw, 20, false, note, "SAME ENGINE FAMILY, NOT YOURS", "SAME ENGINE FAMILY", "SAME FAMILY") : note;
                float nn = Mathf.Min(nw, EvTextW(n, 20, false));
                EvLine(n, 20, words != null ? left + room - nn : left, down, nn, PicLineH, EvSilver, TextAnchor.MiddleLeft, false, panel, 1f);
                if (words != null) room -= nn + 18f;
            }
            if (words != null)
            {
                benchPicW = room;
                benchPicWords = EvLine(words, 20, left, down, room, PicLineH, PicAmber, TextAnchor.MiddleLeft, true, panel, 1f);
            }
            if (real && viewer != null) BenchPictureWords();      // (known at once when the models are in already)
            if (can)
            {
                string cap = real ? "DRAWING" : "PICTURE";
                MenuKit.Button(panel, cap, new Vector2(1f, 1f), new Vector2(-2f, -2f), new Vector2(btnW, btnH), () =>
                {
                    BenchPicture.Drawing = real;
                    focusAfterRebuild = real ? "PICTURE" : "DRAWING";
                    Rebuild();
                }, 15);
                if (real)
                    MenuKit.Button(panel, benchPicBig ? "SMALLER" : "LARGER", new Vector2(1f, 0f), new Vector2(-2f, PicLineH + 2f), new Vector2(btnW, btnH), () => PictureSize(!benchPicBig), 15);
            }
        }

        static readonly Color PicAmber = new Color(1f, 0.76f, 0.28f, 1f);

        /// <summary>A frame of the page (Update): the pad and the keys on the picture; and the foot line, when what should be lit is not
        /// on this model.</summary>
        void BenchPictureTick()
        {
            viewer.InspectKeys(Time.unscaledDeltaTime);
            BenchPictureWords();
        }

        void BenchPictureWords()
        {
            if (benchPicMissing == null || benchPicWords == null || !viewer.LitSettled) return;
            if (viewer.LitCount == 0 && viewer.LitAsked)
            {
                // (as wide as the line it replaces may be: the button stands beside it)
                string s = EvFit(benchPicW, 20, true, benchPicMissing, "NOT ON THIS MODEL", "NOT MODELED");
                float k = Mathf.Clamp(benchPicW / Mathf.Max(1f, EvTextW(s, 20, true)) * 0.98f, 0.5f, 1f);
                benchPicWords.text = s;
                benchPicWords.rectTransform.sizeDelta = new Vector2(benchPicW / k, PicLineH);
                benchPicWords.rectTransform.localScale = new Vector3(k, 1f, 1f);
            }
            benchPicMissing = null;
        }
    }
}
