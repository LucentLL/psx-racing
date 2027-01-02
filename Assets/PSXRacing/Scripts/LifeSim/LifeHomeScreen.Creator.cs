using System.Collections.Generic;
using System.IO;
using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// CREATE YOUR OWN (owner, 2026-12-31: "Can you add the Character Creator I made in Codex?"): the way out of WHO ARE YOU? to a person of the player's
    /// own (People/Wear.cs). He stands large on the same stage and turns; beside him nine groups, one at a time: ready looks, face, hair, top, bottom,
    /// shoes, hat, extra, body (pages of its own: the figure, frame and skin, then 37 dials). A piece is stepped with LEFT / RIGHT, the wheel or the &lt; &gt; buttons; its one or two colors are 18 dyes, "as it was
    /// sewn", or three sliders. SHUFFLE, UNDO, BACK (nothing is kept) and DONE stay where they are. Everything is on one page; nothing scrolls.
    /// The shoulders and PageUp / PageDown go from group to group.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The person he made in NEW GAME, until the career is there; null: one of the ready people.</summary>
        Wear.Look wizMade;

        static readonly string[] CreatorGroups = { "LOOKS", "FACE", "HAIR", "TOP", "BOTTOM", "SHOES", "HAT", "EXTRA", "BODY" };

        /// <summary>The page, over <paramref name="root"/>. <paramref name="start"/>: the look it opens with; <paramref name="done"/> gets the look to keep, <paramref name="back"/> keeps nothing. Both find the page closed.</summary>
        RectTransform CreatorPage(RectTransform root, Wear.Look start, System.Action<Wear.Look> done, System.Action back, LifeState closetOf = null)
        {
            var page = MenuKit.Stretch(root, "Creator", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, tunnelBlack ? new Color(0.045f, 0.045f, 0.045f, 1f) : new Color(0.08f, 0.08f, 0.08f, 1f));
            var c = page.gameObject.AddComponent<PersonCreator>(); if (Closet.Kept(closetOf)) { c.Closet = closetOf; start = Closet.Only(closetOf, start, null); } c.Open(page, start, look => { ShutCreator(page); done(look); }, () => { ShutCreator(page); back(); }); return page;
        }

        static void ShutCreator(RectTransform page) { page.gameObject.SetActive(false); Destroy(page.gameObject); }

        /// <summary>Looks saved with the wardrobe's own program: text files in the folder "Looks" beside the game (where "Music" is).</summary>
        internal static List<(string name, string json)> LookFiles()
        {
            var l = new List<(string, string)>();
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Looks"); if (Application.isMobilePlatform || !Directory.Exists(dir)) return l;
                var f = Directory.GetFiles(dir, "*.json"); System.Array.Sort(f, System.StringComparer.OrdinalIgnoreCase);
                foreach (var p in f) { if (l.Count >= 40) break; var info = new FileInfo(p); if (info.Length > 20000) continue; string t = File.ReadAllText(p); if (t.Contains("\"skinColor\"") || t.Contains("\"face\"")) l.Add((Path.GetFileNameWithoutExtension(p).Replace('_', ' ').ToUpperInvariant(), t)); }
            }
            catch (System.Exception e) { Debug.LogWarning("Looks folder: " + e.Message); }
            return l;
        }
    }

    public sealed class PersonCreator : MonoBehaviour
    {
        RectTransform page, box; PersonStage stage; Wear.Look look; System.Action<Wear.Look> done; System.Action back;
        readonly List<Button> tabs = new List<Button>(); readonly List<string> past = new List<string>(); List<(string name, string json)> files;
        int group = 1, ready = -1, file = -1; float x0, wide, room, line, gap, dye, wheelAt, askedAt; int dyeLines; string mixing, lastTouched; bool waiting = true; int bornAt; Text note; Button shuffle, undo, finish, leave;

        /// <summary>For the checks.</summary>
        public Wear.Look Look => look; public PersonStage Stage => stage; public int Group => group;

        static bool Low => MenuKit.DesignHeight < 700f;
        /// <summary>The career whose closet he dresses from (PlaceShops.cs: what is not in it is sold at the clothing shop); null: everything is there, as in NEW GAME.</summary>
        public LifeState Closet;

        public void Open(RectTransform root, Wear.Look start, System.Action<Wear.Look> yes, System.Action no)
        {
            page = root; done = yes; back = no; look = start; Wear.Draft = drawn = look; bornAt = Time.frameCount; float all = page.rect.width > 100f ? page.rect.width : MenuKit.HalfWidth * 2f, tall = page.rect.height > 100f ? page.rect.height : MenuKit.DesignHeight;
            float head = Low ? 62f : 84f, foot = Low ? 14f : 24f, side = Low ? 24f : 40f; line = Low ? 40f : 46f; gap = Low ? 5f : 8f; wide = Mathf.Clamp(all * 0.42f, 430f, 560f); x0 = -(side + wide);
            // (the title stands over the controls, so that he has the page's whole height)
            var title = MenuKit.Label(page, "CREATE YOUR OWN", Low ? MenuKit.Head : MenuKit.Title, new Vector2(1f, 1f), new Vector2(x0, Low ? -12f : -20f), TextAnchor.MiddleLeft, MenuKit.Accent, wide, height: Low ? 40f : 56f, bold: true); Fits(title, wide);
            var st = MenuKit.Stretch(page, "PersonStage", Vector2.zero, Vector2.one, side, side + wide + 22f, foot, -foot, new Color(0.016f, 0.016f, 0.02f, 1f)); var glass = MenuKit.Stretch(st, "View", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f); glass.gameObject.AddComponent<RawImage>(); stage = glass.gameObject.AddComponent<PersonStage>();
            foreach (float edge in new[] { 0f, 1f }) MenuKit.Stretch(st, "Rule", new Vector2(0f, edge), new Vector2(1f, edge), 0f, 0f, edge > 0.5f ? -2f : 0f, edge > 0.5f ? 0f : 2f, MenuKit.Line).GetComponent<Image>().raycastTarget = false;
            bool slim = all - wide - side * 2f < 480f; MenuKit.Label(st, slim ? "DRAG TO\nTURN" : "DRAG TO TURN", 14, new Vector2(0f, 1f), new Vector2(slim ? 10f : 16f, -6f), TextAnchor.MiddleLeft, new Color(0.50f, 0.50f, 0.53f), slim ? 110f : 200f, height: slim ? 46f : 26f);   // (4:3: beside his hat, not under it)
            note = MenuKit.Label(st, "", MenuKit.Small, new Vector2(0.5f, 0f), new Vector2(0f, 14f), TextAnchor.MiddleCenter, MenuKit.Dim, 400f, height: 30f); note.rectTransform.pivot = new Vector2(0.5f, 0f);

            // nine groups in three lines, the group's own rows, and four buttons that stay
            float th = Low ? 34f : 40f, tw = (wide - 2f * 6f) / 3f, y = -head; for (int i = 0; i < 9; i++) { int g = i; var b = MenuKit.Button(page, LifeGroups[i], new Vector2(1f, 1f), new Vector2(x0 + (i % 3) * (tw + 6f) + tw, y - (i / 3) * (th + 6f)), new Vector2(tw, th), () => Go(g, true), MenuKit.Small); b.name = "Tab " + i; tabs.Add(b); }
            y -= 3f * (th + 6f) + 6f; float bh = Low ? 40f : 46f, dh = Low ? 44f : 52f, half = (wide - 8f) * 0.5f;
            leave = MenuKit.Button(page, "<  BACK", new Vector2(1f, 0f), new Vector2(x0 + half, foot), new Vector2(half, dh), Leave, MenuKit.Small); finish = MenuKit.Button(page, "DONE", new Vector2(1f, 0f), new Vector2(x0 + wide, foot), new Vector2(half, dh), Finish, MenuKit.Body, new Color(0.84f, 0.62f, 0.13f, 1f));
            shuffle = MenuKit.Button(page, "SHUFFLE", new Vector2(1f, 0f), new Vector2(x0 + half, foot + dh + gap), new Vector2(half, bh), Shuffle, MenuKit.Small); undo = MenuKit.Button(page, "UNDO", new Vector2(1f, 0f), new Vector2(x0 + wide, foot + dh + gap), new Vector2(half, bh), Undo, MenuKit.Small);
            // (a phone: the four in one line)
            if (Low) { var four = new[] { leave, shuffle, undo, finish }; float w4 = (wide - 3f * 6f) / 4f; for (int i = 0; i < 4; i++) { var r = (RectTransform)four[i].transform; r.sizeDelta = new Vector2(w4, dh); r.anchoredPosition = new Vector2(x0 + i * (w4 + 6f) + w4, foot); var t = four[i].GetComponentInChildren<Text>(); t.fontSize = 20; MenuKit.FitOneLine(t, w4 - 6f); } }
            float bottom = foot + dh + gap + (Low ? 6f : bh + gap + 14f); room = tall + y - bottom; box = MenuKit.Stretch(page, "Rows", new Vector2(1f, 0f), new Vector2(1f, 1f), x0, -(x0 + wide), bottom, y);
            files = LifeHomeScreen.LookFiles(); note.text = "GETTING THE WARDROBE"; Show(); stage.Near(false); Rows("Tab 1");
        }
        static readonly string[] LifeGroups = { "LOOKS", "FACE", "HAIR", "TOP", "BOTTOM", "SHOES", "HAT", "EXTRA", "BODY" };

        void OnDestroy() { if (Wear.Draft == drawn) Wear.Draft = null; }

        // ---- what he does ----------------------------------------------------------------------------------------------------------------
        void Keep(string what)
        {
            // (a slider that is moved is one step back, not a hundred)
            if (what != null && what == lastTouched && Time.unscaledTime - askedAt < 0.8f) { askedAt = Time.unscaledTime; return; }
            lastTouched = what; askedAt = Time.unscaledTime; past.Add(look.Json); if (past.Count > 60) past.RemoveAt(0); undo.interactable = true;
        }
        /// <summary>He stands there as he is made; among the hair without his hat, which would cover it.</summary>
        void Show() { bare = group == 2 && look.hat != ""; if (bare) { drawn = look.Copy(); drawn.hat = ""; } else drawn = look; Wear.Draft = drawn; stage.Dress(); }
        Wear.Look drawn; bool bare;
        void Wearing(Wear.Look l) { look = Closet != null ? LifeSim.Closet.Only(Closet, l, look) : l; Show(); }
        void Shuffle() { if (waiting) return; Keep(null); ready = file = -1; var any = Wear.Shuffle(look); if (Closet != null) LifeSim.Closet.Any(Closet, any, () => Random.value); Wearing(any); stage.Front(true); Rows(null); }
        void Undo() { if (past.Count == 0) return; string j = past[past.Count - 1]; past.RemoveAt(past.Count - 1); lastTouched = null; Wearing(Wear.Read(j)); Rows(null); }
        void Finish() { if (waiting) return; var l = look.Copy(); done(l); }
        void Leave() { if (mixing != null) { string k = mixing; mixing = null; Rows(k); return; } back(); }
        void Go(int g, bool stay) { g = (g + 9) % 9; if (g == group && mixing == null) return; group = g; mixing = null; stage.Front(true); Rows(stay ? "Tab " + g : null); }

        void Update()
        {
            if (waiting && Wear.Rack(0) != null && !stage.Dressing) { waiting = false; note.text = ""; look = Wear.Read(look.Json); if (Closet != null) look = LifeSim.Closet.Only(Closet, look, null); Show(); Rows(Focus()); }
            if (Time.frameCount - bornAt < 2) return;
            var pad = UnityEngine.InputSystem.Gamepad.current; var kb = UnityEngine.InputSystem.Keyboard.current;
            if (pad != null && pad.buttonEast.wasPressedThisFrame || kb != null && kb.escapeKey.wasPressedThisFrame) { Leave(); return; }
            int d = 0; if (pad != null) d += (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0); if (kb != null) d += (kb.pageDownKey.wasPressedThisFrame ? 1 : 0) - (kb.pageUpKey.wasPressedThisFrame ? 1 : 0);
            if (d != 0) Go(group + (d > 0 ? 1 : -1), true); int w = LifeHomeScreen.PagerWheel(ref wheelAt); if (w != 0 && wheelStep != null && mixing == null) wheelStep(w);
        }
        string Focus() { var es = UnityEngine.EventSystems.EventSystem.current; var s = es != null ? es.currentSelectedGameObject : null; return s != null && s.transform.IsChildOf(page) ? s.name : null; }

        // ---- the rows ---------------------------------------------------------------------------------------------------------------------
        System.Action<int> wheelStep; float at; readonly List<Selectable> items = new List<Selectable>();

        /// <summary>The rows of the group, laid anew; the cursor stays on the control of that name.</summary>
        void Rows(string focus)
        {
            if (focus == null) focus = Focus(); dye = Low ? 29f : 35f; Clear(); if (bare != (group == 2 && look.hat != "")) Show(); note.text = waiting ? note.text : bare ? "WITHOUT THE HAT" : "";
            for (int i = 0; i < 9; i++) MenuKit.MarkTab(tabs[i], i == group); undo.interactable = past.Count > 0; stage.Near(group == 1 || group == 2 || group == 6); stage.Fill(group != 8);
            Fill(); float over = -at - gap - room; if (over > 0.5f && dyeLines > 0) { dye = Mathf.Max(18f, dye - over / dyeLines - 0.5f); Clear(); Fill(); }   // (a page that is too tall gives it up at the dyes)
            var l = new List<Selectable>(); foreach (var t in tabs) l.Add(t); l.AddRange(items); foreach (var b in new[] { shuffle, undo, leave, finish }) l.Add(b);
            MenuNav.Column(l); Selectable on = null; if (focus != null) foreach (var q in l) if (q.name == focus && q.interactable) on = q; if (on == null) on = items.Count > 0 && focus != null && !focus.StartsWith("Tab") ? items[0] : tabs[group];
            MenuNav.Select(on); MenuNav.Defer(MenuNav.Watch(gameObject, tabs[group]), null, l, null);
        }

        void Clear() { for (int i = box.childCount - 1; i >= 0; i--) { var o = box.GetChild(i).gameObject; if (!o.activeSelf) continue; o.SetActive(false); Destroy(o); } at = 0f; dyeLines = 0; items.Clear(); wheelStep = null; }
        void Fill()
        {
            if (waiting) return; if (mixing != null) { Mix(); return; }
            switch (group)
            {
                case 0: Looks(); break; case 1: Faces(); break; case 8: Body(); break;
                case 2: Pieces(Wear.Hair, false); if (look.hair != "hair_bald") Colors("hair", "HAIR COLOR", look.hairColor, Wear.HairDyes, 7, c => { look.hairColor = c; if (look.beard != "") look.beardColor = c; }); break;
                default: int s = group == 3 ? Wear.Top : group == 4 ? Wear.Bottom : group == 5 ? Wear.Shoes : group == 6 ? Wear.Hat : Wear.Extra; Pieces(s, s >= Wear.Hat); Dyes(s); break;
            }
        }

        /// <summary>On one line, whole: smaller letters before three dots.</summary>
        static void Fits(Text t, float w) { while (t.fontSize > 17 && t.preferredWidth > w) t.fontSize--; MenuKit.FitOneLine(t, w); }
        static readonly Navigation NoKeys = new Navigation { mode = Navigation.Mode.None };
        /// <summary>One line of "&lt; name &gt;". <paramref name="wheel"/>: the mouse wheel steps this one.</summary>
        void Pager(string key, string label, string text, string count, System.Action<int> step, bool wheel)
        {
            float bw = 54f, lw = label != null ? wide * 0.30f : 0f, y = at, mid = wide - lw - 2f * (bw + 4f); if (label != null) MenuKit.Label(box, label, MenuKit.Small, new Vector2(0f, 1f), new Vector2(0f, y - (line - 30f) * 0.5f), TextAnchor.MiddleLeft, MenuKit.Dim, lw, height: 30f);
            MenuKit.Button(box, "<", new Vector2(0f, 1f), new Vector2(lw, y), new Vector2(bw, line), () => step(-1), MenuKit.Body).navigation = NoKeys;
            var b = MenuKit.Button(box, text, new Vector2(0f, 1f), new Vector2(lw + bw + 4f, y), new Vector2(mid, line), () => step(1), MenuKit.Small); b.name = key; b.gameObject.AddComponent<ShowroomBrowseKeys>().browse = step; items.Add(b); var t = b.GetComponentInChildren<Text>();
            if (count != null) { t.rectTransform.offsetMin = new Vector2(12f, 0f); t.rectTransform.offsetMax = new Vector2(-84f, 0f); t.alignment = TextAnchor.MiddleLeft; Fits(t, mid - 98f); var n = MenuKit.Label(b.transform, count, 20, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), TextAnchor.MiddleRight, MenuKit.Dim, 80f, height: 30f); n.raycastTarget = false; } else Fits(t, mid - 12f);
            MenuKit.Button(box, ">", new Vector2(0f, 1f), new Vector2(wide - bw, y), new Vector2(bw, line), () => step(1), MenuKit.Body).navigation = NoKeys;
            if (wheel) wheelStep = step; at -= line + gap;
        }

        /// <summary>A rail of the closet: each garment in the color it was bought in.</summary>
        void Rail(int slot, bool none, string label, bool wheel)
        {
            var own = LifeSim.Closet.Rail(Closet, slot); own.RemoveAll(c => Wear.Find(c.id) == null); int k = none ? 0 : -1, off = none ? 1 : 0, n = own.Count + off; if (n == 0) return; string key = "Piece " + slot;
            for (int i = 0; i < own.Count; i++) if (own[i].id == look.Piece(slot) && own[i].first == look.Color(slot, false) && own[i].second == look.Color(slot, true)) k = i + off; if (k < 0) k = 0;
            Pager(key, label, none && k == 0 ? "NONE" : Wear.Find(own[k - off].id).name.ToUpperInvariant(), (k + 1) + " / " + n, d =>
            {
                if (n < 2) return; Keep(key); int to = (k + d + n) % n; var c = none && to == 0 ? null : own[to - off]; look.Piece(slot, c != null ? c.id : ""); look.Color(slot, false, c != null ? c.first : ""); look.Color(slot, true, c != null ? c.second : "");
                Show(); stage.Front(slot != Wear.Extra); Rows(key);
            }, wheel);
            if (label != null) return; MenuKit.Para(box, "This is what you have at home. " + PlaceShops.ClothesName + " in town sells more: " + PlaceShops.Words(slot) + ".", MenuKit.Small, new Vector2(0f, 1f), new Vector2(0f, at - 4f), out _, TextAnchor.UpperLeft, MenuKit.Dim, wide);
        }

        void Pieces(int slot, bool none, string label = null, bool wheel = true)
        {
            if (Closet != null && LifeSim.Closet.IsClothes(slot)) { Rail(slot, none, label, wheel); return; }
            var rack = Wear.Rack(slot); int n = rack.Count + (none ? 1 : 0), k = none ? 0 : -1; for (int i = 0; i < rack.Count; i++) if (rack[i].id == look.Piece(slot)) k = i + (none ? 1 : 0); if (k < 0) k = 0; string key = "Piece " + slot;
            Pager(key, label, none && k == 0 ? "NONE" : rack[k - (none ? 1 : 0)].name.ToUpperInvariant(), (k + 1) + " / " + n, d =>
            {
                Keep(key); int to = (k + d + n) % n; look.Piece(slot, none && to == 0 ? "" : rack[to - (none ? 1 : 0)].id);
                Show(); stage.Front(slot != Wear.Hair && slot != Wear.Extra); Rows(key);
            }, wheel);
        }

        void Dyes(int slot)
        {
            if (Closet != null && LifeSim.Closet.IsClothes(slot)) return;   // (the color it was bought in)
            var p = Wear.Find(look.Piece(slot)); if (p == null) return; var dyes = new string[Wear.Dyes.Length]; for (int i = 0; i < dyes.Length; i++) dyes[i] = Wear.Dyes[i].hex; string k = "dye" + slot;
            Colors(k, (p.first != "" ? p.first : "Color").ToUpperInvariant(), look.Color(slot, false), dyes, 10, c => look.Color(slot, false, c), p.firstDye);
            if (p.two) Colors(k + "b", (p.second != "" ? p.second : "Second color").ToUpperInvariant(), look.Color(slot, true), dyes, 10, c => look.Color(slot, true, c), p.secondDye);
            float half = p.two ? (wide - 8f) * 0.5f : wide, h = Low ? 36f : 42f;
            if (p.two) { var s = MenuKit.Button(box, "SWAP COLORS", new Vector2(0f, 1f), new Vector2(0f, at), new Vector2(half, h), () => { Keep(null); string a = look.Color(slot, false), b = look.Color(slot, true); look.Color(slot, false, b != "" ? b : p.secondDye); look.Color(slot, true, a != "" ? a : p.firstDye); Show(); Rows("swap" + slot); }, 20); s.name = "swap" + slot; items.Add(s); }
            var o = MenuKit.Button(box, "ORIGINAL COLORS", new Vector2(0f, 1f), new Vector2(wide - half, at), new Vector2(half, h), () => { Keep(null); look.Color(slot, false, ""); look.Color(slot, true, ""); Show(); Rows("own" + slot); }, 20); o.name = "own" + slot; items.Add(o); at -= h + gap;
        }

        string mixName; System.Action<string> mixSet; string mixFrom;
        /// <summary>A line with the name of the color, then its dyes; the last one opens the sliders.</summary>
        void Colors(string key, string name, string now, string[] dyes, int across, System.Action<string> set, string own = null, bool title = true)
        {
            float th = title ? (Low ? 24f : 28f) : 0f, h = dye; int n = dyes.Length + 1, rows = (n + across - 1) / across; dyeLines += rows; float w = (wide - (across - 1) * 4f) / across; string said = "";
            for (int i = 0; i < Wear.Dyes.Length; i++) if (across == 10 && Wear.Dyes[i].hex == now) said = Wear.Dyes[i].name; bool mixed = now != "" && System.Array.IndexOf(dyes, now) < 0; if (mixed) said = "YOUR OWN MIX";
            if (title) { MenuKit.Label(box, name, MenuKit.Small, new Vector2(0f, 1f), new Vector2(0f, at), TextAnchor.MiddleLeft, Color.white, wide * 0.68f, height: th); if (said != "") MenuKit.Label(box, said, 20, new Vector2(0f, 1f), new Vector2(wide, at), TextAnchor.MiddleRight, MenuKit.Dim, wide * 0.5f, height: th).rectTransform.pivot = new Vector2(1f, 1f); }
            at -= th; for (int i = 0; i < n; i++)
            {
                bool mix = i == n - 1; string hex = mix ? (mixed ? now : "") : dyes[i]; bool on = mix ? mixed : now == dyes[i]; string id = key + " " + i; var p = new Vector2(i % across * (w + 4f), at - i / across * (h + 4f));
                var b = Swatch(mix ? "MIX" : null, p, new Vector2(w, h), () =>
                {
                    if (mix) { mixing = id; mixName = name; mixSet = set; mixFrom = now != "" ? now : !string.IsNullOrEmpty(own) ? own : "#808080"; Rows("mix0"); return; }
                    if (now == hex) return; Keep(null); set(hex); Show(); Rows(id);
                }, on ? new Color(0.92f, 0.92f, 0.92f, 1f) : new Color(0.17f, 0.17f, 0.18f, 1f)); b.name = id; items.Add(b); var e = b.transform.Find("Edge"); if (e != null) e.gameObject.SetActive(false);
                if (mix && !mixed) { b.GetComponentInChildren<Text>().rectTransform.offsetMin = Vector2.zero; b.GetComponentInChildren<Text>().rectTransform.offsetMax = Vector2.zero; continue; }
                // (the dye lies in the button: the cursor's gold is on the rim alone and never changes the color he looks at)
                float rim = on ? 4f : 2f; var ink = hex == "" ? Wear.Ink(own, new Color(0.4f, 0.4f, 0.4f)) : Wear.Ink(hex, Color.gray); var f = MenuKit.Stretch(b.transform, "Dye", Vector2.zero, Vector2.one, rim, rim, rim, -rim, ink); f.GetComponent<Image>().raycastTarget = false; f.SetAsFirstSibling();
                if (hex == "" && !mix) { var s = MenuKit.Stretch(f, "Own", new Vector2(0f, 0f), new Vector2(1f, 0f), 0f, 0f, 0f, h * 0.34f, new Color(0.92f, 0.92f, 0.92f, 1f)); s.GetComponent<Image>().raycastTarget = false; }
            }
            at -= rows * (h + 4f) - 4f + gap;
        }

        /// <summary>A button of the menu's own kind; one without a word has no text and no edge in it (40 of them are laid anew with every piece, and that has to fit into a frame).</summary>
        Button Swatch(string word, Vector2 at, Vector2 size, UnityEngine.Events.UnityAction press, Color ground)
        {
            if (word != null) return MenuKit.Button(box, word, new Vector2(0f, 1f), at, size, press, 20, ground);
            var r = MenuKit.Rect(box, "Dye", new Vector2(0f, 1f), new Vector2(0f, 1f), at, size, ground); var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = r.GetComponent<Image>(); b.colors = undo.colors; b.onClick.AddListener(press); return b;
        }

        void Mix()
        {
            Color.RGBToHSV(Wear.Ink(mixFrom, Color.gray), out float hue, out float sat, out float val); var hsv = new[] { hue, sat, val };
            MenuKit.Label(box, mixName, MenuKit.Small, new Vector2(0f, 1f), new Vector2(0f, at), TextAnchor.MiddleLeft, Color.white, wide, height: 30f); at -= 34f; var show = MenuKit.Rect(box, "Mixed", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, at), new Vector2(wide, line), Wear.Ink(mixFrom, Color.gray)).GetComponent<Image>(); at -= line + gap;
            string[] names = { "HUE", "STRENGTH", "LIGHT" };
            for (int i = 0; i < 3; i++) { int k = i; Slide("mix" + i, names[i], 0, 100, Mathf.RoundToInt(hsv[i] * 100f), v => v + "", v => { hsv[k] = v * 0.01f; var c = Color.HSVToRGB(Mathf.Min(hsv[0], 0.999f), hsv[1], hsv[2]); show.color = c; mixFrom = "#" + ColorUtility.ToHtmlStringRGB(c).ToLowerInvariant(); Keep("mix"); mixSet(mixFrom); Show(); }); }
            var b = MenuKit.Button(box, "THE DYES AGAIN", new Vector2(0f, 1f), new Vector2(0f, at), new Vector2(wide, line), Leave, MenuKit.Small); b.name = "mixback"; items.Add(b); at -= line + gap;
        }

        /// <summary>The dyes of a frame: one line of them.</summary>
        static readonly string[] Rims = { "", "#242529", "#53545b", "#ae8b66", "#74303c", "#b78035", "#395646", "#303f59", "#e1d8c3" };
        void Faces()
        {
            Pieces(Wear.Face, false, "FACE"); int k = Mathf.Max(0, System.Array.IndexOf(Wear.Beards, look.beard));
            Pager("beard", "BEARD", Wear.BeardNames[k], null, d => { Keep("beard"); look.beard = Wear.Beards[(k + d + Wear.Beards.Length) % Wear.Beards.Length]; Show(); Rows("beard"); }, false);
            if (look.beard != "") Colors("beardink", "", look.beardColor, Wear.HairDyes, 7, c => look.beardColor = c, null, false);
            Pieces(Wear.Glasses, true, "GLASSES", false); var g = Wear.Find(look.glasses); if (g == null || Closet != null) return; Colors("dye" + Wear.Glasses, "", look.glassesColor, Rims, 10, c => look.glassesColor = c, "#2a2a2c", false);
        }

        static readonly string[] Frames = { "REGULAR", "TAPERED", "BROAD" }, FigureNames = { "CLASSIC", "FEMININE", "MASCULINE" }, Supports = { "FULL", "LIGHT", "NONE" }; static readonly int[] FrameOrder = { 1, 0, 2 }, FigureOrder = { 1, 2, 0 };
        int part;
        /// <summary>The body's pages: figure and size, frame and skin, then the dials by the part of him they are about, four to a page (five rows are what every screen has room for).</summary>
        void Body()
        {
            int pages = Parts.Count; part = Mathf.Clamp(part, 0, pages - 1);
            Pager("part", null, Parts[part].name, (part + 1) + " / " + pages, d => { part = (part + d + pages) % pages; Rows("part"); }, true);
            if (part > 1) { Details(Parts[part]); return; }
            if (part == 1) { Three("frame", Frames, FrameOrder, look.frame, f => look.frame = f); Colors("skin", "SKIN", look.skinColor, Wear.Tones, 10, c => look.skinColor = c); return; }
            Three("figure", FigureNames, FigureOrder, look.figure, f => Wear.Figure(look, f)); int s = Wear.Silhouette(look), n = Wear.Silhouettes.Length;
            Pager("silhouette", "SHAPE", s < 0 ? "YOUR OWN" : Wear.Silhouettes[s].name, s < 0 ? n.ToString() : (s + 1) + " / " + n, d => { Keep("silhouette"); Wear.Shaped(look, s < 0 ? (d > 0 ? 0 : n - 1) : (s + d + n) % n); Show(); Rows("silhouette"); }, false);
            Slide("height", "HEIGHT", Wear.LowCm, Wear.HighCm, look.height, Feet, v => { Keep("height"); look.height = v; Show(); }); Slide("weight", "WEIGHT", Wear.LeanBy, Wear.HeavyBy, look.weight, v => v == 0 ? "MIDDLE" : v < 0 ? "LEAN " + -v : "HEAVY " + v, v => { Keep("weight"); look.weight = v; Show(); });
        }
        static List<(string name, int group, int from, int to)> parts;
        /// <summary>For the checks too: the pages by name.</summary>
        public static List<(string name, int group, int from, int to)> Parts
        {
            get
            {
                if (parts != null) return parts; parts = new List<(string, int, int, int)> { ("FIGURE", -1, 0, 0), ("FRAME AND SKIN", -1, 0, 0) };
                for (int g = 0; g < Wear.DialGroups.Length; g++) { int n = Wear.DialGroups[g].Length, k = (n + 3) / 4, each = (n + k - 1) / k; for (int i = 0; i < k; i++) parts.Add((Wear.DialNames[g] + (k > 1 ? " " + (i + 1) : ""), g, i * each, Mathf.Min(n, (i + 1) * each))); if (Wear.DialNames[g] == "HANDS") parts.Add(("GLOVES AND WRIST", -2, 0, 0)); }
                return parts;
            }
        }
        void Three(string key, string[] names, int[] order, int now, System.Action<int> set)
        {
            float w = (wide - 2f * 6f) / 3f; for (int i = 0; i < 3; i++) { int f = order[i]; var b = MenuKit.Button(box, names[f], new Vector2(0f, 1f), new Vector2(i * (w + 6f), at), new Vector2(w, line), () => { if (now == f) return; Keep(null); set(f); Show(); Rows(key + f); }, MenuKit.Small); b.name = key + f; MenuKit.MarkTab(b, now == f); items.Add(b); }
            at -= line + gap;
        }
        static readonly string[] HandKinds = { "", "bare", "glove" }, HandNames = { "AS THE TOP HAS IT", "BARE", "GLOVES" }, Bands = { "", "none", "watch.L", "band.R" }, BandNames = { "AS THE TOP HAS IT", "NOTHING", "WATCH", "SWEATBAND" };
        void Details((string name, int group, int from, int to) page)
        {
            int g = page.group; for (int i = page.from; i < page.to; i++) { var (name, dial, up) = Wear.DialGroups[g][i]; int k = dial; string key = "dial" + k; Slide(key, name, up ? 0 : -100, 100, look.Dial(k), v => v > 0 ? "+" + v : v.ToString(), v => { Keep(key); look.Dial(k, v); Show(); }); }
            void Pick(string key, string label, string[] ids, string[] names, string now, System.Action<string> set) { int k = Mathf.Max(0, System.Array.IndexOf(ids, now)); Pager(key, label, names[k], null, d => { Keep(key); set(ids[(k + d + ids.Length) % ids.Length]); Show(); Rows(key); }, false); }
            if (g >= 0 && Wear.DialNames[g] == "UPPER BODY" && page.from > 0) Pager("support", "SUPPORT", Supports[look.bustSupport], null, d => { Keep("support"); look.bustSupport = (look.bustSupport + d + 3) % 3; Show(); Rows("support"); }, false);
            if (g == -2) { Pick("hands", "GLOVES", HandKinds, HandNames, look.hands, v => look.hands = v); Pick("band", "WRIST", Bands, BandNames, look.band, v => look.band = v); }
        }
        static string Feet(int cm) { int i = Mathf.RoundToInt(cm / 2.54f); return i / 12 + "'" + i % 12 + "\""; }

        void Looks()
        {
            int n = Wear.ReadyLooks.Length; Pager("ready", null, ready < 0 ? "READY LOOKS" : Wear.ReadyLooks[ready].name, ready < 0 ? n.ToString() : (ready + 1) + " / " + n, d => { Keep("ready"); ready = ready < 0 ? (d > 0 ? 0 : n - 1) : (ready + d + n) % n; file = -1; Wearing(Wear.Start(ready)); Rows("ready"); }, true);
            if (files.Count > 0) Pager("file", null, file < 0 ? "YOUR FILES" : files[file].name, file < 0 ? files.Count.ToString() : (file + 1) + " / " + files.Count, d => { Keep("file"); file = file < 0 ? (d > 0 ? 0 : files.Count - 1) : (file + d + files.Count) % files.Count; ready = -1; Wearing(Wear.Read(files[file].json)); Rows("file"); }, false);
            MenuKit.Para(box, "Start from one of these, or press SHUFFLE until somebody comes close. Then change what you like." + (files.Count == 0 && !Application.isMobilePlatform ? " Looks saved in Driver Studio appear here from a folder named Looks beside the game." : ""), MenuKit.Small, new Vector2(0f, 1f), new Vector2(0f, at - 6f), out _, TextAnchor.UpperLeft, MenuKit.Dim, wide);
        }

        /// <summary>A slider's row: name, track, value; LEFT / RIGHT move it by a step, a finger or the mouse takes the handle.</summary>
        void Slide(string key, string label, int min, int max, int now, System.Func<int, string> say, System.Action<int> set)
        {
            var go = MenuKit.Rect(box, key, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, at), new Vector2(wide, line), MenuKit.BtnBg); float lw = wide * 0.36f, vw = 116f; var said = MenuKit.Label(go, label, MenuKit.Small, new Vector2(0f, 0.5f), new Vector2(12f, 0f), TextAnchor.MiddleLeft, Color.white, lw, height: 30f); Fits(said, lw - 12f);
            var val = MenuKit.Label(go, say(now), MenuKit.Small, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), TextAnchor.MiddleRight, MenuKit.Accent, vw, height: 30f); var track = MenuKit.Stretch(go, "Track", Vector2.zero, Vector2.one, lw + 8f, vw + 18f, 0f, 0f);
            void Off(RectTransform r) => r.GetComponent<Image>().raycastTarget = false; Off(MenuKit.Stretch(track, "Bar", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), 0f, 0f, -4f, 4f, new Color(0f, 0f, 0f, 0.6f))); var area = MenuKit.Stretch(track, "FillArea", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), 0f, 0f, -4f, 4f);
            var fill = MenuKit.Stretch(area, "Fill", Vector2.zero, new Vector2(0f, 1f), 0f, 0f, 0f, 0f, MenuKit.Accent); Off(fill); var ha = MenuKit.Stretch(track, "HandleArea", Vector2.zero, Vector2.one, 8f, 8f, 6f, -6f); var h = MenuKit.Stretch(ha, "Handle", Vector2.zero, new Vector2(0f, 1f), 0f, 0f, 0f, 0f, new Color(0.92f, 0.92f, 0.92f, 1f)); h.sizeDelta = new Vector2(18f, 0f); Off(h);
            var s = go.gameObject.AddComponent<Slider>(); s.targetGraphic = go.GetComponent<Image>(); s.fillRect = fill; s.handleRect = h; s.wholeNumbers = true; s.minValue = min; s.maxValue = max; s.SetValueWithoutNotify(now); var c = s.colors; c.highlightedColor = new Color(1.35f, 1.35f, 1.45f); c.pressedColor = Color.white; c.selectedColor = new Color(1.60f, 1.30f, 0.60f); s.colors = c;
            s.onValueChanged.AddListener(v => { int k = Mathf.RoundToInt(v); val.text = say(k); set(k); }); s.name = key; items.Add(s); at -= line + gap;
        }
    }
}
