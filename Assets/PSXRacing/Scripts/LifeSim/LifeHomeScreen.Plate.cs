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

        /// <summary>
        /// CHANGE PLATE on ONE screen (MENUS-1222; owner 12-22, slides 6 and 7: it was two pages, the plate on one and
        /// SAVE on the other). Left: the car's own tail with the plate being typed on it, and the plate flat under it;
        /// right: four rows of keys, the edits, SAVE and CANCEL. A keyboard types straight into it (Backspace, Enter,
        /// Escape); a pad's cursor goes round each row and from the bottom to the top (LinkPlateKeys).
        /// </summary>
        void BuildPlate()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            bool opened = plateDraft == null || plateDraftCar != car.id;
            if (opened) { plateDraftCar = car.id; plateDraft = PlateLamps.PlateOf(car); }
            StripName("CHANGE PLATE");
            float y = CdTop, room = CdTop - CdFloor;
            float lw = Mathf.Round(ColW * 0.36f), rx = ColL + lw + 14f, rw = ColR - rx;

            // ---- the car wearing it, and the plate ----
            // The plate is as wide as its column (it is what the page is for), the car above it wears the same letters.
            float ph = Mathf.Min((lw - 20f) * 0.5f, room * 0.46f), pw = ph * 2f, fh = ph + 42f, vh = room - fh - CdGap;
            var stage = CdPanel("PlateCar", ColL, y, lw, vh);
            var spec = CarCatalog.Get(car.specId);
            if (spec != null)
            {
                Viewer.ShowOwned(car, spec);
                Viewer.AttachTail(stage);
            }
            CdPanel("PlateCard", ColL, y - vh - CdGap, lw, fh);
            var go = new GameObject("PlatePicture");
            go.transform.SetParent(body, false);
            plateDraftImg = go.AddComponent<RawImage>();
            plateDraftImg.raycastTarget = false;
            var rt = plateDraftImg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(ColL + (lw - pw) * 0.5f, y - vh - CdGap - 10f);
            rt.sizeDelta = new Vector2(pw, ph);
            float ty = y - vh - CdGap - ph - 14f;
            plateDraftText = EvLine("8 OF 8", 22, ColL + 12f, ty, 80f, 24f, Color.white);
            bool keys = !Application.isMobilePlatform && UnityEngine.InputSystem.Keyboard.current != null;
            EvLine(keys ? "FREE  ·  TYPE IT, ENTER SAVES" : "FREE OF CHARGE", 20, ColL + 96f, ty, lw - 108f, 24f, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);

            // ---- the keys: ten a row, then the edits, then SAVE and CANCEL ----
            const int Per = 10;
            const float G = 6f;
            float save = Mathf.Clamp(room * 0.17f, 62f, 96f), edit = Mathf.Clamp(room * 0.12f, 48f, 66f);
            float kh = Mathf.Min((room - save - edit - 2f * CdGap - 3f * G) / 4f, 92f);
            float kw = (rw - G * (Per - 1)) / Per;
            plateKeys.Clear();
            void Key(char c, int row, int col, int span)
            {
                float w = kw * span + G * (span - 1);
                var b = MenuKit.Button(body, c == ' ' ? "SPACE" : c.ToString(), new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(rx + col * (kw + G), w), y - row * (kh + G)), new Vector2(w, kh), () => PlateType(c), c == ' ' ? 20 : 24);
                b.gameObject.name = "Key_" + (c == ' ' ? "SPACE" : c == '-' ? "DASH" : c.ToString());
                plateKeys.Add((b, row, col, col + span - 1));
            }
            string[] rows = { "1234567890", "ABCDEFGHIJ", "KLMNOPQRST", "UVWXYZ-" };
            for (int r = 0; r < rows.Length; r++)
                for (int i = 0; i < rows[r].Length; i++) Key(rows[r][i], r, i, 1);
            Key(' ', 3, 7, 3);
            y -= 4f * (kh + G) - G + CdGap;

            void Edit(string label, int col, int span, UnityEngine.Events.UnityAction act)
            {
                float w = kw * span + G * (span - 1);
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(rx + col * (kw + G), w), y), new Vector2(w, edit), act, 20);
                b.gameObject.name = "Btn_PLATE_" + label.Replace(' ', '_');
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), w - 12f);
                plateKeys.Add((b, 4, col, col + span - 1));
            }
            Edit("DELETE", 0, 3, PlateDelete);
            Edit("CLEAR", 3, 3, () => { plateDraft = ""; ShowDraft(); });
            Edit("ISSUED NUMBER", 6, 4, () => { plateDraft = PlateLamps.NumberFor(Random.Range(int.MinValue, int.MaxValue)); ShowDraft(); });
            y -= edit + CdGap;

            float sw = kw * 7f + G * 6f, cw = kw * 3f + G * 2f;
            var sb = CdAction("Btn_PLATE_SAVE_PLATE", "SAVE PLATE", null, rx, y, sw, save, MenuKit.Accent, PlateSave);
            var cb = CdAction("Btn_PLATE_CANCEL", "CANCEL", null, rx + sw + G, y, cw, save, CdPressBg, PlateCancel, null, 24);
            plateKeys.Add((sb, 5, 0, 6));
            plateKeys.Add((cb, 5, 7, 9));
            ShowDraft();
            PlateListen(true);
            if (opened && Application.isPlaying) PlateAwake(!PlateFromKeys());
        }

        /// <summary>The page was opened with the keyboard or the mouse, not with a pad: the letters go straight in,
        /// ENTER saves, and the menu's cursor waits for an arrow key or a pad.</summary>
        static bool PlateFromKeys()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || Application.isMobilePlatform) return false;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            return pad == null || System.Math.Max(kb.lastUpdateTime, mouse != null ? mouse.lastUpdateTime : 0.0) >= pad.lastUpdateTime;
        }

        void PlateType(char c)
        {
            if (plateDraft == null) return;
            if (plateDraft.Length < PlateLamps.MaxChars) plateDraft += c;
            else Toast("A PLATE HOLDS " + PlateLamps.MaxChars + " CHARACTERS");
            ShowDraft();
        }

        void PlateDelete()
        {
            if (!string.IsNullOrEmpty(plateDraft)) plateDraft = plateDraft.Substring(0, plateDraft.Length - 1);
            ShowDraft();
        }

        void PlateSave()
        {
            var car = GarageCar;
            string t = PlateLamps.Clean(plateDraft);
            if (car == null || t.Length == 0) { Toast("A PLATE NEEDS 1 TO " + PlateLamps.MaxChars + " CHARACTERS"); return; }
            car.plate = t;
            plateDraft = null;
            LifeSimManager.Save();
            tab = "carmenu"; Rebuild();
            Toast("PLATE NOW " + t);
        }

        void PlateCancel() { plateDraft = null; tab = "carmenu"; Rebuild(); }

        void ShowDraft()
        {
            string t = PlateLamps.Clean(plateDraft);
            if (plateDraftImg != null) plateDraftImg.texture = PlateLamps.FaceTex(t);
            if (plateDraftText != null)
            {
                plateDraftText.text = plateDraft.Length + " OF " + PlateLamps.MaxChars;
                plateDraftText.color = t.Length == 0 ? MenuKit.Bad : Color.white;
            }
            if (viewer != null && viewer.Visible) viewer.ShowPlate(t);
        }

        // ---------------- a real keyboard, and the pad's cursor ----------------

        /// <summary>The page's controls by row and by the key columns they span.</summary>
        readonly System.Collections.Generic.List<(Button b, int row, int from, int to)> plateKeys = new System.Collections.Generic.List<(Button, int, int, int)>();
        UnityEngine.InputSystem.Keyboard plateKb;
        /// <summary>Letters are coming from the keyboard: the menu's cursor sleeps (W A S D and SPACE are letters now,
        /// ENTER saves the plate, also after a click on a key) until an arrow key or a pad wakes it.</summary>
        bool plateTyping;

        void PlateListen(bool on)
        {
            var kb = on ? UnityEngine.InputSystem.Keyboard.current : null;
            if (kb == plateKb) return;
            if (plateKb != null) plateKb.onTextInput -= PlateChar;
            plateKb = kb;
            if (plateKb != null) plateKb.onTextInput += PlateChar;
        }

        void PlateChar(char c)
        {
            if (this == null) { if (plateKb != null) plateKb.onTextInput -= PlateChar; return; }   // the scene is gone
            if (tab != "plate" || plateDraft == null) return;
            c = char.ToUpperInvariant(c);
            if (PlateLamps.Allowed.IndexOf(c) < 0) return;
            // SPACE while the cursor is awake is the press of the key under it, as everywhere in the menus.
            if (c == ' ' && !plateTyping) return;
            PlateAwake(false);
            PlateType(c);
        }

        void PlateAwake(bool cursor)
        {
            plateTyping = !cursor;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null) es.sendNavigationEvents = cursor;
        }

        /// <summary>Once a frame: true when the page used the frame's keys itself.</summary>
        bool TickPlate()
        {
            if (tab != "plate")
            {
                if (plateKb != null) PlateListen(false);
                if (plateTyping) PlateAwake(true);
                return false;
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != plateKb) PlateListen(true);   // one plugged in on the page
            if (kb == null) return false;
            if (plateTyping)
            {
                var pad = UnityEngine.InputSystem.Gamepad.current;
                if (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ||
                    kb.tabKey.wasPressedThisFrame ||
                    (pad != null && (pad.dpad.ReadValue().sqrMagnitude > 0.1f || pad.leftStick.ReadValue().sqrMagnitude > 0.3f || pad.buttonSouth.wasPressedThisFrame)))
                    PlateAwake(true);
                else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { PlateSave(); return true; }
            }
            if (kb.backspaceKey.wasPressedThisFrame) { PlateDelete(); return true; }
            return false;
        }

        /// <summary>LEFT and RIGHT go round a row, DOWN from the last row to the first, UP and DOWN to the key above or
        /// under (UP from the first row stays the strip's BACK).</summary>
        void LinkPlateKeys()
        {
            if (tab != "plate") return;
            Button At(int row, int col)
            {
                foreach (var k in plateKeys) if (k.b != null && k.row == row && col >= k.from && col <= k.to) return k.b;
                return null;
            }
            int last = 0;
            foreach (var k in plateKeys) last = Mathf.Max(last, k.row);
            foreach (var k in plateKeys)
            {
                if (k.b == null) continue;
                int mid = (k.from + k.to) / 2;
                var nav = k.b.navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnLeft = At(k.row, k.from > 0 ? k.from - 1 : 9);
                nav.selectOnRight = At(k.row, k.to < 9 ? k.to + 1 : 0);
                if (k.row > 0) nav.selectOnUp = At(k.row - 1, mid);
                nav.selectOnDown = At(k.row < last ? k.row + 1 : 0, mid);
                k.b.navigation = nav;
            }
        }
    }
}
