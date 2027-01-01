using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE DESK AS A PLACE (LAB "deskset", 2026-12-25): the stage's second view, leaned back in the chair, with everything on
    /// the desk in it at any window's shape; and what stands there can be picked, in both views.
    ///
    /// Every thing (PcRoom.Things) has a button of the window's own over it: a click, a tap, or A and ENTER on the one the
    /// cursor is on. So the pad and the keyboard walk the desk like any menu. Leaned back, each has its name under it. Bent to
    /// the screen, the name shows under the pointer only and the pad stays on the screen; where the window has no room for the
    /// phone beside the monitor (4:3), two small keys at its right edge stand for the phone and the mail.
    /// </summary>
    public sealed partial class DeviceStage
    {
        sealed class Spot
        {
            public string id;
            public Button button;
            public RectTransform rt, plate;
            public Text word;
            public DeskSpot look;
        }

        /// <summary>The house: a thing was picked ("pc", "printer", "mail", "phone", "cds").</summary>
        public Action<string> Picked;
        /// <summary>The house: the camera has come to rest (what stands on the desk can be picked only now).</summary>
        public Action Arrived;
        /// <summary>The house's words for a thing.</summary>
        public Func<string, string> Caption;

        bool desk;
        Vector3 deskPos, fromPos;
        Quaternion deskRot = Quaternion.identity, fromRot = Quaternion.identity;
        float deskFov = 51f, fromFov = 51f;
        readonly List<Spot> spots = new List<Spot>();
        PcRoom spotsOf;
        Button phoneKey, mailKey;

        /// <summary>He leans back: the whole desk is in the picture.</summary>
        public bool Leaned => desk && up;
        /// <summary>There is a desk to lean back to.</summary>
        public bool CanLean => roomOn && room != null && room.Set && !room.Shop;
        public PcRoom Room => room;
        /// <summary>The phone in its base can be seen in the view he has.</summary>
        public bool PhoneInSight => up && roomOn && room != null && room.Set && (desk || room.PhoneWhole);
        /// <summary>That place of the window is on the phone on the desk.</summary>
        public bool PhoneAt(Vector2 pixel)
        {
            foreach (var s in spots) if (s.id == "phone" && s.look.on && RectTransformUtility.RectangleContainsScreenPoint(s.rt, pixel, null)) return true;
            return false;
        }

        /// <summary>Back in the chair, or bent to the screen again.</summary>
        public void Lean(bool back)
        {
            if (!up || back && !CanLean || desk == back) return;
            desk = back;
            fromPos = cam.transform.position; fromRot = cam.transform.rotation; fromFov = cam.fieldOfView;
            if (Application.isPlaying) { moveStart = 0f; moveClock = 0f; PlaceSpots(); }
            else Snap();
        }

        /// <summary>The leaned-back view: the delivery's own desk pose, as wide as it takes to have everything on the desk in it.</summary>
        void FrameDesk(float aspect)
        {
            deskPos = restPos; deskRot = restRot; deskFov = restFov;
            if (!CanLean) return;
            var inv = Quaternion.Inverse(deskRot);
            float need = 0.36f;
            foreach (var t in room.Things)
                for (int i = 0; i < 8; i++)
                {
                    var v = inv * (Corner(t, i) - deskPos);
                    if (v.z < 0.05f) continue;
                    need = Mathf.Max(need, Mathf.Abs(v.y / v.z) + 0.012f, (Mathf.Abs(v.x / v.z) + 0.02f) / aspect);
                }
            deskFov = Mathf.Clamp(2f * Mathf.Atan(need) * Mathf.Rad2Deg, 20f, 95f);
        }

        static Vector3 Corner(PcRoom.Thing t, int i) =>
            t.at.TransformPoint(t.box.center + Vector3.Scale(t.box.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));

        // ------------------------------------------------------------------
        //  the buttons over the things
        // ------------------------------------------------------------------

        void ClearSpots()
        {
            foreach (var s in spots) { if (s.rt != null) Kill(s.rt.gameObject); if (s.plate != null) Kill(s.plate.gameObject); }
            spots.Clear();
            spotsOf = null;
            foreach (var b in new[] { phoneKey, mailKey }) if (b != null) Kill(b.gameObject);
            phoneKey = mailKey = null;
        }

        void MakeSpots()
        {
            if (spotsOf == room) return;
            ClearSpots();
            spotsOf = room;
            if (room == null || chrome == null) return;
            // (the machine first, so that what stands before it takes the press)
            var order = new List<PcRoom.Thing>(room.Things);
            order.Sort((a, b) => Rank(a.id).CompareTo(Rank(b.id)));
            foreach (var t in order)
            {
                string id = t.id;
                var s = new Spot { id = id };
                var go = new GameObject("Btn_desk_" + id, typeof(RectTransform));
                go.transform.SetParent(chrome.transform, false);
                s.rt = (RectTransform)go.transform;
                s.rt.anchorMin = s.rt.anchorMax = s.rt.pivot = Vector2.zero;
                var img = go.AddComponent<Image>();
                img.color = Color.clear;
                s.button = go.AddComponent<Button>();
                s.button.transition = Selectable.Transition.None;
                s.button.onClick.AddListener(() => Picked?.Invoke(id));
                s.look = go.AddComponent<DeskSpot>();
                s.look.Frame(s.rt);
                var plate = new GameObject("DeskName_" + id, typeof(RectTransform));
                plate.transform.SetParent(chrome.transform, false);
                s.plate = (RectTransform)plate.transform;
                s.plate.anchorMin = s.plate.anchorMax = s.plate.pivot = Vector2.zero;
                var pi = plate.AddComponent<Image>();
                pi.color = new Color(0.05f, 0.05f, 0.055f, 0.90f);
                pi.raycastTarget = false;
                s.word = MenuKit.Label(plate.transform, id, MenuKit.MinLabelSize, new Vector2(0.5f, 0.5f), Vector2.zero, TextAnchor.MiddleCenter, Color.white, 300f, 30f, bold: true);
                s.word.raycastTarget = false;
                s.look.plate = pi;
                spots.Add(s);
            }
            phoneKey = Key("Btn_device_phone", "phone");
            mailKey = Key("Btn_device_mail", "mail");
        }

        static int Rank(string id) => id == "pc" ? 0 : id == "printer" ? 1 : 2;

        Button Key(string name, string id)
        {
            var b = MenuKit.Button(chrome.transform, "", new Vector2(1f, 0f), Vector2.zero, new Vector2(48f, 48f), () => Picked?.Invoke(id), MenuKit.MinLabelSize);
            b.gameObject.name = name;
            var rt = (RectTransform)b.transform;
            rt.pivot = new Vector2(1f, 0f);
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            var g = new GameObject("Glyph", typeof(RectTransform));
            g.transform.SetParent(b.transform, false);
            var i = g.AddComponent<Image>();
            i.sprite = MenuIcons.Get(id); i.raycastTarget = false; i.preserveAspect = true; i.color = MenuKit.Accent;
            i.rectTransform.sizeDelta = new Vector2(34f, 34f);
            return b;
        }

        /// <summary>What the pad's cursor walks while he leans back: the machine first.</summary>
        public List<Selectable> Keys()
        {
            var list = new List<Selectable>();
            foreach (var s in spots) if (s.button != null && s.rt.gameObject.activeSelf) list.Add(s.button);
            return list;
        }

        /// <summary>The buttons where the things are in the picture now (none while the camera moves).</summary>
        void PlaceSpots()
        {
            if (chrome == null) return;
            if (!roomOn || room == null || !room.Set) { if (spots.Count > 0) ClearSpots(); return; }   // (at the shop: his phone is there to be picked, nobody leans back)
            MakeSpots();
            int w = Mathf.Max(1, cam.pixelWidth), h = Mathf.Max(1, cam.pixelHeight);
            float px = h / MenuKit.DesignHeight, W = w / px, H = h / px;
            // how far the monitor reaches to both sides: what is behind it is not there to be picked
            float sideL = WorldToPixel(transform.TransformPoint(new Vector3(-0.211f, 0.30f, 0f))).x / px, sideR = WorldToPixel(transform.TransformPoint(new Vector3(0.211f, 0.30f, 0f))).x / px;
            foreach (var s in spots)
            {
                var t = room.Things.Find(k => k.id == s.id);
                bool on = t != null && !Moving && (desk || s.id != "pc") && !(s.id == "phone" && !desk && !room.PhoneWhole);
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int i = 0; on && i < 8; i++)
                {
                    var p = WorldToPixel(Corner(t, i)) / px;
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
                if (on && !desk) { if (t.at.localPosition.x < 0f) x1 = Mathf.Min(x1, sideL); else x0 = Mathf.Max(x0, sideR); }
                x0 = Mathf.Max(x0, 2f); y0 = Mathf.Max(y0, 2f); x1 = Mathf.Min(x1, W - 2f); y1 = Mathf.Min(y1, H - 2f);
                on &= x1 - x0 > 30f && y1 - y0 > 24f;
                if (s.rt.gameObject.activeSelf != on) s.rt.gameObject.SetActive(on);
                s.look.named = desk;
                s.look.on = on;
                if (!on) { s.look.Paint(); continue; }
                s.rt.anchoredPosition = new Vector2(x0, y0);
                s.rt.sizeDelta = new Vector2(x1 - x0, y1 - y0);
                var nav = s.button.navigation; nav.mode = desk ? Navigation.Mode.Explicit : Navigation.Mode.None; s.button.navigation = nav;
                Name(s, W, H, sideL, sideR);
            }
            if (desk) Untangle(H);
            bool small = !desk && !Moving && !room.PhoneWhole;
            if (phoneKey != null)
            {
                phoneKey.gameObject.SetActive(small); mailKey.gameObject.SetActive(small && !room.Shop);
                ((RectTransform)phoneKey.transform).anchoredPosition = new Vector2(-10f, 72f);
                ((RectTransform)mailKey.transform).anchoredPosition = new Vector2(-10f, 14f);
            }
        }

        /// <summary>A thing's name: over the mail and the phone, under the rest, inside the window.</summary>
        void Name(Spot s, float W, float H, float sideL, float sideR)
        {
            string words = Caption != null ? Caption(s.id) : s.id.ToUpperInvariant();
            if (s.word.text != words) s.word.text = words;
            float pw = Mathf.Ceil(s.word.preferredWidth) + 24f, ph = 30f;
            s.word.rectTransform.sizeDelta = new Vector2(pw, ph);
            s.plate.sizeDelta = new Vector2(pw, ph);
            Vector2 at = s.rt.anchoredPosition, size = s.rt.sizeDelta;
            float x = at.x + size.x * 0.5f - pw * 0.5f, y = s.id == "mail" || s.id == "phone" ? at.y + size.y + 6f : at.y - ph - 6f;
            x = Mathf.Clamp(x, 6f, W - pw - 6f); y = Mathf.Clamp(y, 6f, H - ph - 6f);
            // (not over the monitor and not over a note on it: beside them, away from the glass)
            if (s.id == "mail") x = Mathf.Max(6f, Mathf.Min(x, sideL - pw - 6f)); else if (s.id == "phone") x = Mathf.Min(W - pw - 6f, Mathf.Max(x, sideR + 6f));
            float px = Mathf.Max(1, cam.pixelHeight) / MenuKit.DesignHeight;
            foreach (var note in room.Stuck)
            {
                if (note == null) continue;
                var r = note.GetComponent<Renderer>().bounds;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var p = WorldToPixel(r.center + Vector3.Scale(r.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))) / px;
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
                if (x + pw <= x0 || x >= x1 || y + ph <= y0 || y >= y1) continue;
                x = (x0 + x1) * 0.5f < W * 0.5f ? Mathf.Max(6f, x0 - pw - 6f) : Mathf.Min(W - pw - 6f, x1 + 6f);
                if (x + pw > x0 && x < x1) y = Mathf.Max(6f, y0 - ph - 4f);   // (no room beside it: under it, on the head of the phone itself)
            }
            s.plate.anchoredPosition = new Vector2(x, y);
        }

        /// <summary>Two names never lie over each other: the later one goes up until it is free.</summary>
        void Untangle(float H)
        {
            for (int i = 1; i < spots.Count; i++)
                for (int k = 0; k < i; k++)
                {
                    if (!spots[i].look.on || !spots[k].look.on) continue;
                    Rect a = new Rect(spots[i].plate.anchoredPosition, spots[i].plate.sizeDelta), b = new Rect(spots[k].plate.anchoredPosition, spots[k].plate.sizeDelta);
                    if (a.Overlaps(b)) spots[i].plate.anchoredPosition = new Vector2(a.x, Mathf.Min(b.yMax + 4f, H - a.height - 6f));
                }
        }

        int captionFrame;

        void TickSpots()
        {
            if (!roomOn || room == null || !room.Set || chrome == null) return;
            if (Moving) { captionFrame = 0; return; }
            if (captionFrame-- <= 0) { captionFrame = 20; PlaceSpots(); }   // (a letter came, a disc was sold)
            bool ring = PhoneLine.Ringing;
            if (phoneKey != null && phoneKey.gameObject.activeSelf)
            {
                var i = phoneKey.transform.Find("Glyph").GetComponent<Image>();
                i.color = ring && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? Color.white : MenuKit.Accent;
            }
            foreach (var s in spots)
            {
                if (s.id == "phone") s.look.call = ring && s.look.on;
                s.look.hush = PhoneLine.Busy && !(s.id == "phone" && room.PhoneRings);   // (a call's window stands over half of the names: only the phone's own stays, while it rings here)
            }
        }
    }

    /// <summary>A thing on the desk under the pointer or the cursor: a thin amber frame round it, and its name.</summary>
    public sealed class DeskSpot : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Image plate;
        /// <summary>Its name is on show all the time (leaned back), or under the pointer only.</summary>
        public bool named, on, call, hush;
        /// <summary>The cursor shows the name also where it is not on show all the time (the garage); quiet: the pointer is on another thing.</summary>
        public bool keyed, quiet;
        /// <summary>How much of a name that is on show all the time is to be seen (the garage's names fade).</summary>
        public float shown = 1f;
        /// <summary>Under the pointer, or the cursor is on it.</summary>
        public bool Lit => on && !hush && (over || selected && !quiet && (named || keyed));
        public bool Over => over;
        bool selected, over;
        readonly List<GameObject> lines = new List<GameObject>();

        public void Frame(RectTransform at)
        {
            foreach (var (a, b, size) in new[] { (new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2.5f)), (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2.5f)),
                                                 (new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(2.5f, 0f)), (new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(2.5f, 0f)) })
            {
                var go = new GameObject("Line", typeof(RectTransform));
                go.transform.SetParent(at, false);
                var i = go.AddComponent<Image>();
                i.color = MenuKit.Accent; i.raycastTarget = false;
                i.rectTransform.anchorMin = a; i.rectTransform.anchorMax = b; i.rectTransform.sizeDelta = size;
                i.rectTransform.anchoredPosition = Vector2.zero;
                lines.Add(go);
            }
            Paint();
        }

        public void Paint()
        {
            bool lit = Lit;
            foreach (var l in lines) if (l.activeSelf != lit) l.SetActive(lit);
            if (plate == null) return;
            bool show = on && !hush && (named && shown > 0.01f || lit || call);
            if (plate.gameObject.activeSelf != show) plate.gameObject.SetActive(show);
            plate.color = lit || call ? MenuKit.Accent : new Color(0.05f, 0.05f, 0.055f, 0.90f * shown);
            var t = plate.GetComponentInChildren<Text>(true);
            if (t != null)
            {
                t.color = lit || call ? new Color(0.08f, 0.07f, 0.05f) : new Color(1f, 1f, 1f, shown);
                var o = t.GetComponent<Outline>();
                if (o != null) o.enabled = !(lit || call);
            }
        }

        void OnDisable() { selected = over = false; }
        void Update() => Paint();
        public void OnSelect(BaseEventData e) { selected = true; Paint(); }
        public void OnDeselect(BaseEventData e) { selected = false; Paint(); }
        public void OnPointerEnter(PointerEventData e) { over = true; Paint(); }
        public void OnPointerExit(PointerEventData e) { over = false; Paint(); }
    }
}
