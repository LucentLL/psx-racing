using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// PLATES-1220 (owner 12-20, slide 2: "option for player to customize plates"). The car's page (MY CARS, OPEN THIS
    /// CAR) shows the car's plate; CHANGE PLATE opens this page: the plate as it will look, a key grid (A-Z, 0-9,
    /// space, dash; 1 to 8 characters), DELETE, CLEAR, ISSUED NUMBER, SAVE and CANCEL. Free of charge. One screen,
    /// nothing scrolls: every key is a Button, so the pad, the keys, the mouse and touch all reach it (MenuNav).
    /// The text lives in the save (<see cref="OwnedCar.plate"/>); the car the player drives wears it
    /// (<see cref="CarLights"/> asks <see cref="PlateLamps.PlayerPlate"/>).
    /// </summary>
    public partial class LifeHomeScreen
    {
        string plateDraft, plateDraftCar;
        RawImage plateDraftImg;
        Text plateDraftText;

        /// <summary>The car page's plate: beside the two rows of actions (the first screen), the plate's picture and
        /// PLATE ABC-1234, which opens CHANGE PLATE; on a page too narrow for that, a third row under them.</summary>
        void PlateDoor(OwnedCar car, float x, float rowY, ref float y)
        {
            if (car == null) return;
            string plate = PlateLamps.PlateOf(car);
            float w = ColR - x;
            bool beside = w >= 150f;
            float bx = beside ? x : ColL, bw = beside ? w : Mathf.Min(300f, (ColW - 20f) / 3f), by = beside ? rowY : y - 52f;
            var captured = car;
            var b = MenuKit.Button(body, "PLATE  " + plate, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(bx, bw), by),
                new Vector2(bw, 44f), () => { garageCarId = captured.id; plateDraft = null; tab = "plate"; Rebuild(); }, 16,
                new Color(0.16f, 0.22f, 0.40f, 1f));
            b.gameObject.name = "Btn_CHANGE_PLATE";
            MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), bw - 12f);
            // the plate itself, as the car wears it
            float ph = 44f, pw = ph * 2f;
            float px = beside ? bx + (bw - pw) * 0.5f : bx + bw + 10f, py = beside ? by - 52f : by;
            var go = new GameObject("PlatePicture");
            go.transform.SetParent(body, false);
            var ri = go.AddComponent<RawImage>();
            ri.texture = PlateLamps.FaceTex(plate);
            ri.raycastTarget = false;
            var rt = ri.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(MenuKit.ColLeft(px, pw), py);
            rt.sizeDelta = new Vector2(pw, ph);
            if (!beside) y -= 52f;
        }

        void BuildPlate()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            if (plateDraft == null || plateDraftCar != car.id) { plateDraftCar = car.id; plateDraft = PlateLamps.PlateOf(car); }
            float y = -14f;
            PageHeader(ref y, "CHANGE PLATE");

            // the plate as it will look, and the rule beside it
            float pw = Mathf.Min(320f, ColW * 0.42f), ph = pw * 0.5f;
            var go = new GameObject("PlatePicture");
            go.transform.SetParent(body, false);
            plateDraftImg = go.AddComponent<RawImage>();
            plateDraftImg.raycastTarget = false;
            var rt = plateDraftImg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(MenuKit.ColLeft(ColL, pw), y);
            rt.sizeDelta = new Vector2(pw, ph);
            float tx = ColL + pw + 20f, tw = ColR - tx;
            MenuKit.Label(body, Clip(car.displayName, 40), 18, new Vector2(0.5f, 1f), new Vector2(tx, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, tw, height: 28f, bold: true).raycastTarget = false;
            plateDraftText = MenuKit.Label(body, "", 16, new Vector2(0.5f, 1f), new Vector2(tx, y - 32f),
                TextAnchor.MiddleLeft, Color.white, tw, height: 26f);
            plateDraftText.raycastTarget = false;
            var rule = MenuKit.Label(body, "1 TO 8: A-Z, 0-9, SPACE, DASH  ·  FREE", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(tx, y - 62f), TextAnchor.MiddleLeft, MenuKit.Dim, tw, height: 22f);
            rule.raycastTarget = false;
            MenuKit.FitOneLine(rule, tw);
            ShowDraft();
            y -= ph + 14f;

            // the keys: 10 a row
            const string keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -";
            const int per = 10;
            const float gap = 6f, kh = 44f;
            float kw = (ColW - gap * (per - 1)) / per;
            for (int i = 0; i < keys.Length; i++)
            {
                char c = keys[i];
                float x = ColL + (i % per) * (kw + gap), ky = y - (i / per) * (kh + gap);
                string label = c == ' ' ? "SPACE" : c.ToString();
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, kw), ky),
                    new Vector2(kw, kh), () =>
                    {
                        if (plateDraft.Length < PlateLamps.MaxChars) plateDraft += c;
                        ShowDraft();
                    }, 20);
                b.gameObject.name = "Key_" + (c == ' ' ? "SPACE" : c == '-' ? "DASH" : c.ToString());
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), kw - 6f);
            }
            y -= ((keys.Length + per - 1) / per) * (kh + gap) + 6f;

            // the steps
            float sw = (ColW - gap * 4f) / 5f;
            int k = 0;
            void Step(string label, UnityEngine.Events.UnityAction act, Color? bg)
            {
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + k * (sw + gap), sw), y),
                    new Vector2(sw, 46f), act, 16, bg);
                b.gameObject.name = "Btn_PLATE_" + label.Replace(' ', '_');
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), sw - 12f);
                k++;
            }
            Step("DELETE", () => { if (plateDraft.Length > 0) plateDraft = plateDraft.Substring(0, plateDraft.Length - 1); ShowDraft(); }, null);
            Step("CLEAR", () => { plateDraft = ""; ShowDraft(); }, null);
            Step("ISSUED NUMBER", () => { plateDraft = PlateLamps.NumberFor(Random.Range(int.MinValue, int.MaxValue)); ShowDraft(); }, null);
            var capturedCar = car;
            Step("SAVE PLATE", () =>
            {
                string t = PlateLamps.Clean(plateDraft);
                if (t.Length == 0) { Toast("A PLATE NEEDS 1 TO 8 CHARACTERS"); return; }
                capturedCar.plate = t;
                plateDraft = null;
                LifeSimManager.Save();
                tab = "carmenu"; Rebuild();
                Toast("PLATE NOW " + t);
            }, new Color(0.20f, 0.30f, 0.24f, 1f));
            Step("CANCEL", () => { plateDraft = null; tab = "carmenu"; Rebuild(); }, GoBg);
            y -= 54f;
        }

        void ShowDraft()
        {
            string t = PlateLamps.Clean(plateDraft);
            if (plateDraftImg != null) plateDraftImg.texture = PlateLamps.FaceTex(t);
            if (plateDraftText != null)
                plateDraftText.text = (t.Length == 0 ? "(EMPTY)" : t) + "   ·   " + plateDraft.Length + " OF " + PlateLamps.MaxChars;
        }
    }
}
