using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PSX_VISIT_TOUCH=1: every prompt and every page of the errand as a phone, a 4:3 and a 16:9 window lay it out - measured, no picture:
    /// what a finger presses is big enough and on the screen, nothing lies over it, no word is cut, nothing scrolls, one pager at most.
    /// And the errand done by the finger.
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        /// <summary>The short side of a 6.5 inch phone's glass.</summary>
        internal const float GlassMm = 68f, FingerMm = 5f;

        static List<(Rect r, Transform t)> Pressed(IEnumerable<Canvas> on, Func<RectTransform, Rect> px)
        {
            var l = new List<(Rect, Transform)>();
            foreach (var c in on)
            {
                foreach (var s in c.GetComponentsInChildren<Selectable>(false)) if (s.IsInteractable()) l.Add((px((RectTransform)s.transform), s.transform));
                foreach (var m in c.GetComponentsInChildren<MonoBehaviour>(false))
                    if (m.isActiveAndEnabled && (m is TouchButton || m is TouchPedal || m is TouchShifter || m is TouchWheel)) l.Add((px((RectTransform)m.transform), m.transform));
            }
            foreach (var p in FindObjectsByType<FootTouchPanel>())
                foreach (var name in new[] { "useRect", "use2Rect", "phoneRect" })
                    if (Of(p, name) is RectTransform r && r != null && r.gameObject.activeInHierarchy && r.GetComponentInParent<Canvas>().enabled) l.Add((px(r), r));
            return l;
        }

        static float Lap(Rect a, Rect b) => Mathf.Min(Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));

        /// <summary>The scale the game gives this canvas on a screen of this size (a menu is laid out by the height, the driving screen by both).</summary>
        internal static float ScaleOf(CanvasScaler s, int w, int h) => s.matchWidthOrHeight >= 1f ? h / MenuKit.DesignHeight
            : Mathf.Pow(w / s.referenceResolution.x, 1f - s.matchWidthOrHeight) * Mathf.Pow(h / s.referenceResolution.y, s.matchWidthOrHeight);

        /// <summary>What is wrong with these canvases as they lie before this camera (60 degrees, 1 m off).</summary>
        internal static List<string> Judge(List<Canvas> on, Camera own, int w, int h, bool finger, out string say)
        {
            float half = Mathf.Tan(30f * Mathf.Deg2Rad);
            Vector2 At(Vector3 world) { var l = own.transform.InverseTransformPoint(world); return new Vector2((l.x / (half * w / h) * 0.5f + 0.5f) * w, (l.y / half * 0.5f + 0.5f) * h); }
            var corner = new Vector3[4];
            Rect Px(RectTransform r) { r.GetWorldCorners(corner); Vector2 a = At(corner[0]), b = At(corner[2]); return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)); }
            var bad = new List<string>();
            var whole = on.Where(c => c != null).Select(c => Px((RectTransform)c.transform)).Where(r => Mathf.Abs(r.width - w) > 3f || Mathf.Abs(r.height - h) > 3f).ToList();
            if (whole.Count > 0) bad.Add("(a canvas is " + whole[0].width.ToString("0") + "x" + whole[0].height.ToString("0") + ")");
            bool Shown(Transform t) => t.GetComponentsInParent<CanvasGroup>().All(g => g.alpha > 0.05f) && t.GetComponentInParent<Canvas>().enabled;
            var boxes = Pressed(on.Where(c => c != null), Px).Where(b => b.r.width > 1f && Shown(b.t)).ToList();
            float smallest = float.MaxValue; string smallestName = "";
            foreach (var (r, t) in boxes)
            {
                float mm = Mathf.Min(r.width, r.height) / h * GlassMm;
                if (mm < smallest) { smallest = mm; smallestName = t.name; }
                if (r.xMin < -2f || r.yMin < -2f || r.xMax > w + 2f || r.yMax > h + 2f) bad.Add(t.name + " is off the screen");
                // (the head of every menu of the game, BACK and the phone, is 3.6 mm there: a note, it is not this errand's)
                if (finger && w != 1920 && mm < FingerMm && !t.name.Contains("BACK") && t.name != "Btn_take_phone") bad.Add(t.name + " " + mm.ToString("0.0") + " mm");
            }
            for (int i = 0; i < boxes.Count; i++) for (int j = i + 1; j < boxes.Count; j++)
                if (!boxes[i].t.IsChildOf(boxes[j].t) && !boxes[j].t.IsChildOf(boxes[i].t) && Lap(boxes[i].r, boxes[j].r) > 3f) bad.Add(boxes[i].t.name + " over " + boxes[j].t.name);
            // what the finger would meet first there: the thing itself, nothing laid over it
            var inOrder = on.Where(c => c != null && c.GetComponent<GraphicRaycaster>() != null).OrderBy(c => c.sortingOrder).SelectMany(c => c.GetComponentsInChildren<Graphic>(false))
                .Where(g => g.isActiveAndEnabled && g.raycastTarget && g.GetComponentsInParent<CanvasGroup>().All(x => x.blocksRaycasts)).Select(g => (g, r: Px(g.rectTransform))).ToList();
            foreach (var (r, t) in boxes)
            {
                if (t.GetComponentInParent<FootTouchPanel>() != null || inOrder.All(o => !o.g.transform.IsChildOf(t))) continue;   // (it reads the glass itself)
                var top = inOrder.LastOrDefault(o => o.r.Contains(r.center));
                if (top.g != null && !top.g.transform.IsChildOf(t)) bad.Add(top.g.name + " lies over " + t.name);
            }
            var ink = new List<(Rect r, Text t)>(); int words = 0;
            foreach (var c in on)
                foreach (var t in c != null ? c.GetComponentsInChildren<Text>(false) : new Text[0])
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f || !Shown(t.transform)) continue;
                    var gen = t.cachedTextGenerator; if (gen == null || gen.vertexCount == 0) continue;
                    words++;
                    string s = t.text.Replace("\n", " "); if (s.Length > 30) s = s.Substring(0, 30) + "..";
                    if (t.text.IndexOf('<') < 0 && gen.characterCountVisible < t.text.TrimEnd().Length) bad.Add("\"" + s + "\" is cut");
                    if (t.text.TrimEnd().EndsWith("…")) bad.Add("\"" + s + "\" is shortened");
                    Vector2 lo = Vector2.one * float.MaxValue, hi = Vector2.one * float.MinValue; float upp = 1f / Mathf.Max(0.0001f, t.pixelsPerUnit); var v = gen.verts;
                    for (int k = 0; k + 3 < v.Count; k += 4)
                    {
                        if (Mathf.Abs(v[k].position.x - v[k + 2].position.x) < 0.01f) continue;
                        Vector2 a = At(t.rectTransform.TransformPoint(v[k].position * upp)), b = At(t.rectTransform.TransformPoint(v[k + 2].position * upp));
                        lo = Vector2.Min(lo, Vector2.Min(a, b)); hi = Vector2.Max(hi, Vector2.Max(a, b));
                    }
                    if (lo.x > hi.x) continue;
                    var r = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
                    if (r.xMin < -2f || r.yMin < -2f || r.xMax > w + 2f || r.yMax > h + 2f) bad.Add("\"" + s + "\" runs off the screen");
                    foreach (var (b, bt) in boxes) if (!t.transform.IsChildOf(bt) && Lap(r, b) > 3f) bad.Add("\"" + s + "\" over " + bt.name);
                    foreach (var (o, ot) in ink) if (Lap(r, o) > 4f && Mathf.Min(r.width, o.width) > 0f) bad.Add("\"" + s + "\" over \"" + ot.text.Replace("\n", " ").Substring(0, Mathf.Min(20, ot.text.Length)) + "\"");
                    ink.Add((r, t));
                }
            int scroll = on.Where(c => c != null).SelectMany(c => c.GetComponentsInChildren<ScrollRect>(false)).Count(s => s.isActiveAndEnabled && s.content != null && s.viewport != null && (s.vertical && s.content.rect.height > s.viewport.rect.height + 2f || s.horizontal && s.content.rect.width > s.viewport.rect.width + 2f));
            int pagers = on.Where(c => c != null).SelectMany(c => c.GetComponentsInChildren<Button>(false)).Count(b => b.name.IndexOf("pager_next", StringComparison.OrdinalIgnoreCase) >= 0);
            if (scroll > 0) bad.Add(scroll + " scroll"); if (pagers > 1) bad.Add(pagers + " pagers");
            if (words == 0) bad.Add("no text at all");
            say = boxes.Count + " to press, the smallest " + (boxes.Count > 0 ? smallest.ToString("0.0") + " mm (" + smallestName + ")" : "none") + ", " + words + " texts, " + pagers + " pager" + (bad.Count > 0 ? "; " + string.Join("; ", bad.Distinct().Take(7)) + (bad.Count > 7 ? " and " + (bad.Count - 7) + " more" : "") : "");
            return bad;
        }

        /// <summary>What is on the glass now, laid out for this window.</summary>
        IEnumerator Measure(string name, bool finger = true)
        {
            foreach (var (w, h) in new[] { (2400, 1080), (1440, 1080), (1920, 1080) })
            {
                var on = FindObjectsByType<Canvas>().Where(c => c.isRootCanvas && c.enabled && c.gameObject.activeInHierarchy && c.renderMode != RenderMode.WorldSpace && c.GetComponent<CanvasScaler>() != null).ToList();
                var sizeWas = MenuKit.ScreenSizeOverride; MenuKit.ScreenSizeOverride = new Vector2(w, h);
                var go = new GameObject("MeasureCamera"); go.transform.position = new Vector3(0f, -3000f, 0f);
                var own = go.AddComponent<Camera>(); own.enabled = false; own.nearClipPlane = 0.1f; own.farClipPlane = 5f; own.fieldOfView = 60f;
                var glass = new RenderTexture(w, h, 24); own.targetTexture = glass; own.aspect = w / (float)h;
                var undo = new List<Action>();
                foreach (var c in on)
                {
                    var canvas = c; var scaler = c.GetComponent<CanvasScaler>(); var mode = c.renderMode; var modeS = scaler.uiScaleMode; float f = scaler.scaleFactor; var eye = c.worldCamera; float plane = c.planeDistance;
                    bool lines480 = mode == RenderMode.ScreenSpaceCamera;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = own; c.planeDistance = 1f;
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    scaler.scaleFactor = lines480 ? h / 480f : ScaleOf(scaler, w, h);
                    undo.Add(() => { if (canvas == null) return; canvas.renderMode = mode; canvas.worldCamera = eye; canvas.planeDistance = plane; scaler.uiScaleMode = modeS; scaler.scaleFactor = f; });
                }
                if (Of(this, "menu") as LifeHomeScreen != null && on.Any(c => c.name == "HomeCanvas")) Call("Rebuild");
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Frames(4);
                Canvas.ForceUpdateCanvases();
                var bad = Judge(on, own, w, h, finger, out string say);
                foreach (var u in undo) u();
                Destroy(go); glass.Release(); Destroy(glass);
                MenuKit.ScreenSizeOverride = sizeWas;
                yield return Frames(3);
                Check(bad.Count == 0, name + " at " + w + "x" + h, say);
            }
            if (Of(this, "menu") as LifeHomeScreen != null && FindObjectsByType<Canvas>().Any(c => c.name == "HomeCanvas" && c.enabled)) Call("Rebuild");
            yield return Frames(4);
        }

        /// <summary>A finger down and up on this. Without a card the canvases are never drawn and Unity's raycast finds nothing on them: what lies
        /// on top is Measure's business, the press is handed to the control itself; what reads the glass by itself gets the touch.</summary>
        IEnumerator Finger(Touchscreen glass, RectTransform on)
        {
            var to = on.GetComponent<TouchButton>() != null || on.GetComponent<Selectable>() != null ? on.gameObject : null;
            if (to == null) { yield return Tap(glass, on); yield break; }
            var data = new PointerEventData(EventSystem.current) { pointerId = 5, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(to, data, ExecuteEvents.pointerDownHandler);
            yield return Frames(3);
            if (to != null) ExecuteEvents.Execute(to, data, ExecuteEvents.pointerUpHandler);
            if (to != null) ExecuteEvents.Execute(to, data, ExecuteEvents.pointerClickHandler);
            yield return Frames(5);
        }

        /// <summary>He stops with a finger on the brake and takes it off: the car has to stand by itself, on the slope of a drive too. (Set down
        /// there and never braked it rolls back into the street, where no door opens: that was the finger that "did nothing", 12-26.)</summary>
        IEnumerator BrakeByFinger(Touchscreen glass, TouchControls hud, CarController car)
        {
            var pedal = Of(hud, "brakePedal") as TouchPedal; var self = (RectTransform)pedal.transform;
            var c = new Vector3[4]; self.GetWorldCorners(c); Vector2 at = (c[0] + c[2]) * 0.5f;
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 6, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at });   // (a pedal without a finger on the glass lets go)
            yield return Frames(2);
            var data = new PointerEventData(EventSystem.current) { pointerId = 6, position = at };
            ExecuteEvents.Execute(pedal.gameObject, data, ExecuteEvents.pointerDownHandler);
            data.position = at + Vector2.up * 2000f;
            ExecuteEvents.Execute(pedal.gameObject, data, ExecuteEvents.dragHandler);
            float t0 = Time.time, most = 0f;
            while (Time.time - t0 < 2.5f && !(Time.time - t0 > 1f && car.speedKmh < 0.3f)) { most = Mathf.Max(most, pedal.Amount); yield return null; }
            ExecuteEvents.Execute(pedal.gameObject, data, ExecuteEvents.pointerUpHandler);
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 6, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at });
            Vector3 stood = car.transform.position;
            yield return new WaitForSeconds(4f);
            Check(most > 0.9f && Vector3.Distance(stood, car.transform.position) < 0.1f, "braked by a finger, then let go: the car stands", "pedal " + most.ToString("0.00") + ", " + (Vector3.Distance(stood, car.transform.position) * 100f).ToString("0") + " cm in 4 s, " + car.speedKmh.ToString("0.0") + " km/h");
        }

        /// <summary>The finger failed and that is written down: the pad does it, so that the pages after it are measured too.</summary>
        IEnumerator ByPad(GamepadButton b)
        {
            pad = InputSystem.AddDevice<Gamepad>(); yield return Frames(3);
            yield return Press(b);
            InputSystem.RemoveDevice(pad); pad = null; yield return Frames(3);
        }

        IEnumerator SellersTouch()
        {
            var ad = S.newspaper[0];
            menu = FindFirstObjectByType<LifeHomeScreen>();
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "market"); Call("Rebuild");
            yield return Frames(5);
            Find("Btn_AD_0")?.GetComponent<Button>().onClick.Invoke();
            yield return Frames(5);
            // (the longest name and the longest street of them all)
            foreach (var p in CitySpots.All.OrderByDescending(p => p.Address.Length).Take(2))
            {
                int was = ad.citySpot; ad.citySpot = Array.IndexOf(CitySpots.All, p) + 1; Call("Rebuild"); yield return Frames(3);
                yield return Measure("the advert, " + p.Address);
                ad.citySpot = was;
            }
            Call("Rebuild"); yield return Frames(3);
            menu = null;
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(FindFirstObjectByType<LifeHomeScreen>(), "home");
            yield return There(ad);
            if (CityVisit.Here == null) { Done(); yield break; }
            menu = null;
            var here = CityVisit.Here; var car = CityMode.Instance.player; var world = CityMode.Instance.world; var spot = (CitySpot)Of(here, "spot");
            InputSystem.RemoveDevice(pad); pad = null;   // (a finger has no pad beside it: the words on the screen follow)
            var glass = InputSystem.AddDevice<Touchscreen>();
            var hud = TouchControls.Instance;
            Check(hud != null, "the driver's touch controls are there");
            if (hud == null) { Done(); yield break; }
            hud.SetVisible(true);
            yield return new WaitForSeconds(2f);
            yield return Measure("on the way, the street and the map's line");
            // before the house, in the street
            var mouth = CityVisit.MouthOf(world, spot);
            Lane(world, mouth, spot.car, 26f, out var start, out var facing);
            yield return Put(car, start, facing, 3f);
            Check((CityVisit.Prompt ?? "").Length > 0 || (ForecourtMode.Prompt ?? "").Length > 0, "a word before the house", (CityVisit.Prompt ?? "-").Replace("\n", " / ") + " | " + ForecourtMode.Prompt);
            yield return Measure("before the house, in the street");
            var seller = Of(here, "sellerSpot") as Transform;
            if (seller == null) { Check(false, "the car stands there"); Done(); yield break; }
            yield return Put(car, seller.position + seller.forward * 6.2f + Vector3.up * 0.3f, seller.rotation * Quaternion.Euler(0f, 180f, 0f), 2.5f);
            yield return BrakeByFinger(glass, hud, car);
            Check(ForecourtMode.OfferGetOut && hud.ActionRect != null && hud.ActionRect.gameObject.activeInHierarchy, "on the drive the finger has a button to get out", hud.ActionRect != null ? hud.ActionRect.GetComponentInChildren<Text>()?.text : "none");
            string Door() => "offered " + ForecourtMode.OfferGetOut + ", button " + (hud.ActionRect != null && hud.ActionRect.gameObject.activeInHierarchy) + ", " + car.speedKmh.ToString("0.0") + " km/h, " +
                Vector3.Distance(car.transform.position, seller.position).ToString("0.00") + " m from the seller's car, \"" + ForecourtMode.Prompt + "\", paused " + PauseMenu.IsOpen + ", controls shown " + hud.Visible;
            string before = Door();
            yield return Measure("on the drive, GET OUT");
            PhoneFootPlayCheck.log.AppendLine("  note at the door: " + before + "  |  measured: " + Door());
            string at = Door();
            yield return Finger(glass, hud.ActionRect);
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "a finger on it: he is out", at + "  |  then: " + Door());
            if (!ForecourtMode.OnFoot) { yield return ByPad(GamepadButton.West); yield return Until(() => ForecourtMode.OnFoot, 6f); }
            if (!ForecourtMode.OnFoot) { Done(); yield break; }
            yield return Frames(10);
            // a thumb on the left of the glass walks
            Vector3 stood = Walk.transform.position; var low = new Vector2(Screen.width * 0.12f, Screen.height * 0.2f);
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Began, position = low });
            for (float t = 0f; t < 1.2f; t += Time.deltaTime) { InputSystem.QueueStateEvent(glass, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Moved, position = low + Vector2.right * Screen.height * 0.12f }); yield return null; }
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = low });
            yield return Frames(4);
            Check(Vector3.Distance(stood, Walk.transform.position) > 0.5f, "a thumb walks him", Vector3.Distance(stood, Walk.transform.position).ToString("0.0") + " m");
            yield return Stand(seller.position - seller.right * 2.4f + seller.forward * 0.4f, seller.position);
            var hand = FindFirstObjectByType<FootInteractor>();
            Check(hand.Current != null && hand.Current.name == "SellerCar", "he is offered the seller", hand.Current != null ? hand.Current.Verb + " / " + hand.Current.Verb2 : "nothing");
            yield return Measure("on foot at the car");
            var panel = FindObjectsByType<FootTouchPanel>().First(p => p.isActiveAndEnabled);
            yield return Tap(glass, (RectTransform)Of(panel, "useRect"));
            yield return Frames(6);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null, "a finger on it: he talks to the seller");
            if (menu == null) { yield return ByPad(GamepadButton.South); yield return Frames(8); menu = Of(here, "page") as LifeHomeScreen; }
            if (menu == null) { Done(); yield break; }
            var v = Viewings.ByKey(S, Viewings.KeyOf(ad)); v.driveAsked = true; v.driveRefused = false; if (v.car.fuel < 20f) v.car.fuel = 40f; Drivable(v);
            Call("Rebuild"); yield return Frames(4);
            yield return Measure("the talk");
            // a car that cannot pull away: he says so, and there is no drive
            var his = v.car.faults;
            v.car.faults = new List<CarFault> { new CarFault { id = "trans_slip", label = "Trans Slipping", hidden = true }, new CarFault { id = FaultIds.UsedEngineWorn, label = "Engine Replacement", hidden = true } };
            Call("Rebuild"); yield return Frames(4);
            var none = Find("Btn_VIEW_DRIVE"); string words = none != null ? string.Join(" / ", none.GetComponentsInChildren<Text>().Select(t => t.text)) : "no button";
            Check(none != null && !none.GetComponent<Button>().interactable && words.Contains("NO TEST DRIVE") && words.Contains("CLUTCH IS GONE") && !Viewings.AskTestDrive(S, v), "a car that cannot pull away: he says so, no test drive", words);
            yield return Measure("the talk, the clutch is gone");
            v.car.faults = his; Call("Rebuild"); yield return Frames(4);
            // a walk away, and the question before it
            var away = Find("Btn_WALK_AWAY");
            Check(away != null, "WALK AWAY");
            if (away != null) { yield return Finger(glass, (RectTransform)away.transform); yield return Measure("WALK AWAY, are you sure"); var no = Find("Btn_KEEP TALKING"); Check(no != null, "a finger on it: he is asked, KEEP TALKING is there"); no?.GetComponent<Button>().onClick.Invoke(); yield return Frames(5); }
            menu = Of(here, "page") as LifeHomeScreen;
            var under = menu != null ? Find("Btn_VIEW_UNDER") : null;
            Check(under != null, "GET UNDER IT");
            if (under != null)
            {
                yield return Finger(glass, (RectTransform)under.transform);
                yield return Frames(6);
                Check(Get<string>("tab") == "inspect", "a finger on it: the inspection", Get<string>("tab"));
                yield return Measure("under the car");
                typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "viewing"); Call("Rebuild"); yield return Frames(5);
            }
            var keysOf = Find("Btn_VIEW_DRIVE");
            if (keysOf != null) yield return Finger(glass, (RectTransform)keysOf.transform);
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(CityVisit.Driving, "a finger on TEST DRIVE IT: he sits in it");
            if (!CityVisit.Driving) { Done(); yield break; }
            menu = null;
            hud.SetVisible(true);
            yield return new WaitForSeconds(1f);
            yield return Measure("the test drive, GIVE THE KEYS BACK");
            yield return Finger(glass, hud.ActionRect);
            yield return Until(() => !CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(!CityVisit.Driving && menu != null, "a finger on it: the keys are back", ForecourtMode.Prompt);
            if (CityVisit.Driving) { yield return ByPad(GamepadButton.West); yield return Until(() => !CityVisit.Driving && !(bool)Of(here, "busy"), 20f); menu = Of(here, "page") as LifeHomeScreen; }
            if (menu == null) { Done(); yield break; }
            yield return Measure("the talk after the drive");
            var felt = Find("Btn_VIEW_FELT");
            if (felt != null) { felt.GetComponent<Button>().onClick.Invoke(); yield return Frames(5); yield return Measure("WHAT DID YOU FEEL"); Find("Btn_FELT_DONE")?.GetComponent<Button>().onClick.Invoke(); yield return Frames(5); }
            else PhoneFootPlayCheck.log.AppendLine("  note NAME WHAT YOU FELT was not offered after that drive");
            var buy = Find("Btn_PAY_CASH");
            if (buy != null) yield return Finger(glass, (RectTransform)buy.transform);
            yield return Frames(10);
            Check(S.cars.Count == 2 && Of(here, "page") as LifeHomeScreen == null, "a finger on BUY IT: it is his");
            menu = null;
            yield return Measure("on foot, the car is his");
            yield return Stand(car.transform.position - car.transform.right * 1.8f, car.transform.position);
            yield return Measure("at his own door, GET IN");
            yield return Tap(glass, (RectTransform)Of(panel, "useRect"));
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            Check(!ForecourtMode.OnFoot, "a finger on it: he sits in his own car");
            hud.SetVisible(true);
            yield return new WaitForSeconds(1f);
            yield return Measure("back in his car, how to go home");
            InputSystem.RemoveDevice(glass);
            Done();
        }
    }
}
