using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE PRINTED TRACK MAP (round MENUS-1217 r2): paper, not a screen - black and grey lines on white.
    /// The streets in grey (the venue's baked street picture), the route as a heavy black line, the start a
    /// black square, the finish a chequered one (both read without colour, with their words), the
    /// checkpoints in numbered rings from the route's checkpoint file, and the street a checkpoint stands on
    /// beside its ring where the words have room.
    /// </summary>
    public class PaperMap : MaskableGraphic
    {
        List<Vector2> route = new List<Vector2>();
        readonly List<Vector2> rings = new List<Vector2>();
        Vector2 start, finish;
        bool loop;
        float size;

        static readonly Color Ink = new Color(0.06f, 0.06f, 0.07f, 1f), Paper = new Color(0.97f, 0.96f, 0.92f, 1f);

        /// <summary>Draw the map, <paramref name="sz"/> units square, its top left at (left, top) of the sheet.
        /// Returns how many checkpoints it numbered.</summary>
        public static int Build(RectTransform sheet, TrackCatalog.TrackDef def, float left, float top, float sz)
        {
            var frame = MenuKit.Rect(sheet, "PaperMap", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, top), new Vector2(sz, sz), Ink);
            frame.GetComponent<Image>().raycastTarget = false;
            var ground = MenuKit.Stretch(frame, "Ground", Vector2.zero, Vector2.one, 2f, 2f, 2f, -2f, Color.white);
            ground.gameObject.AddComponent<RectMask2D>();
            if (def == null || !Edition.Ships(def)) return 0;
            var pts = TrackCatalog.Sample(def, TrackCatalog.Spacing);
            if (pts == null || pts.Count < 2) return 0;
            RouteGeo.Frame(def, pts, out var centre, out float span);
            float s = sz - 4f;
            Vector2 L(float x, float z) => new Vector2((x - centre.x) / span * s, (z - centre.y) / span * s);

            // the streets, grey
            string key = RouteGeo.StreetKey(def);
            var streets = key != null ? Resources.Load<Texture2D>("RouteMaps/" + key) : null;
            if (streets != null)
            {
                var go = new GameObject("Streets", typeof(RectTransform));
                go.transform.SetParent(ground, false);
                var img = go.AddComponent<RawImage>();
                img.texture = streets;
                img.color = new Color(0.62f, 0.62f, 0.64f, 1f);
                img.raycastTarget = false;
                img.rectTransform.anchorMin = Vector2.zero; img.rectTransform.anchorMax = Vector2.one;
                img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
            }

            var gGo = new GameObject("Route", typeof(RectTransform), typeof(CanvasRenderer));
            gGo.transform.SetParent(ground, false);
            var g = gGo.AddComponent<PaperMap>();
            g.raycastTarget = false;
            g.color = Ink;
            g.rectTransform.anchorMin = g.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            g.rectTransform.sizeDelta = new Vector2(s, s);
            g.size = s;
            foreach (var p in pts) g.route.Add(L(p.x, p.z));
            var ends = RouteGeo.EndsOf(def, pts);
            g.loop = ends.finish < 0;
            g.start = g.route[Mathf.Clamp(ends.start, 0, g.route.Count - 1)];
            g.finish = g.loop ? g.start : g.route[Mathf.Clamp(ends.finish, 0, g.route.Count - 1)];

            // the checkpoints, from the route's own file
            int n = 0;
            var labels = new List<Rect>();
            Text Word(string t, Vector2 at, int fs, bool bold, TextAnchor a, float w)
            {
                var lab = MenuKit.Label(g.rectTransform, t, fs, new Vector2(0.5f, 0.5f), at, a, Ink, w, 24f, bold);
                var ol = lab.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                return lab;
            }
            // r3: words never sit on the route: each label tries eight sides of its mark and takes the first
            // whose box is clear of the route, the rings and the other words, inside the map; a white ground behind it.
            Vector2 mid = Vector2.zero;
            foreach (var q in g.route) mid += q;
            mid /= g.route.Count;
            bool ClearOfRoute(Rect r)
            {
                var big = new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f);
                foreach (var q in g.route) if (big.Contains(q)) return false;
                return true;
            }
            bool Inside(Rect r) => r.xMin > -s * 0.5f + 4f && r.xMax < s * 0.5f - 4f && r.yMin > -s * 0.5f + 4f && r.yMax < s * 0.5f - 4f;
            bool Place(string t, Vector2 mark, float gapR, int fs, bool bold)
            {
                float tw = t.Length * (fs * 0.62f) + 12f, th = 24f;
                var away = mark - mid; if (away.sqrMagnitude < 1f) away = Vector2.up;
                float a0 = Mathf.Atan2(away.y, away.x);
                for (int k = 0; k < 24; k++)
                {
                    float a = a0 + ((k % 8) % 2 == 0 ? 1 : -1) * (((k % 8) + 1) / 2) * Mathf.PI / 4f;
                    float reach = 1f + (k / 8) * 0.9f;   // three rings of tries, each further out
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var c = mark + new Vector2(d.x * (gapR + tw * 0.5f), d.y * (gapR + th * 0.5f)) * reach;
                    var r = new Rect(c.x - tw * 0.5f, c.y - th * 0.5f, tw, th);
                    if (!Inside(r) || !ClearOfRoute(r)) continue;
                    bool hit = false;
                    foreach (var o in labels) if (o.Overlaps(r)) { hit = true; break; }
                    if (hit) continue;
                    labels.Add(r);
                    var bg = MenuKit.Rect(g.rectTransform, "LabelGround", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), c, new Vector2(tw, th), Color.white);
                    bg.GetComponent<Image>().raycastTarget = false;
                    Word(t, c, fs, bold, TextAnchor.MiddleCenter, tw);
                    return true;
                }
                return false;
            }
            labels.Add(new Rect(g.start.x - 11f, g.start.y - 11f, 22f, 22f));
            if (!g.loop) labels.Add(new Rect(g.finish.x - 12f, g.finish.y - 12f, 24f, 24f));
            PSXRacing.CheckpointFile.Gate[] gates = null;
            if (def.IsCityRace && !string.IsNullOrEmpty(def.cityRoute))
            {
                var ch = PSXRacing.CheckpointFile.ChainFor(PSXRacing.CheckpointFile.Load(def.cityRoute), def.Reversed);
                if (ch != null && ch.cps != null)
                {
                    n = ch.loop != 0 ? ch.cps.Length : ch.cps.Length - 1;
                    gates = ch.cps;
                    for (int i = 0; i < n; i++)
                    {
                        var at = L(gates[i].x, gates[i].z);
                        g.rings.Add(at);
                        Word((i + 1).ToString(), at, 17, true, TextAnchor.MiddleCenter, 30f);
                        labels.Add(new Rect(at.x - 13f, at.y - 13f, 26f, 26f));
                    }
                }
            }
            Place(g.loop ? "START / FINISH" : "START", g.start, 14f, 18, true);
            if (!g.loop) Place("FINISH", g.finish, 15f, 18, true);
            if (gates != null)
            {
                // a street is named once, at the first gate on it that has room
                string named = null;
                for (int i = 0; i < n; i++)
                {
                    string nm = gates[i].name;
                    if (string.IsNullOrEmpty(nm) || nm == named) continue;
                    if (Place(nm.ToUpperInvariant(), g.rings[i], 14f, 17, false)) named = nm;
                }
            }
            // the north mark: an arrow and a clean N (no outline: the menu's black outline made it a blot)
            // beside the map's frame, outside it (r3: in a corner it sat on the route's end)
            var north = MenuKit.Label(frame, "N", 20, new Vector2(1f, 1f), new Vector2(26f, -28f), TextAnchor.MiddleCenter, Ink, 24f, height: 24f, bold: true);
            north.rectTransform.pivot = new Vector2(1f, 1f);
            var nol = north.GetComponent<Outline>();
            if (nol != null) nol.enabled = false;
            var arrow = MenuKit.Rect(frame, "NorthArrow", new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(14f, -4f), new Vector2(4f, 22f), Ink);
            arrow.GetComponent<Image>().raycastTarget = false;
            foreach (float turn in new[] { -38f, 38f })   // its head
            {
                var barb = MenuKit.Rect(frame, "NorthArrowHead", new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(14f, -3f), new Vector2(4f, 13f), Ink);
                barb.GetComponent<Image>().raycastTarget = false;
                barb.localRotation = Quaternion.Euler(0f, 0f, turn);
            }
            return n;
        }

        void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var nrm = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - nrm, c, Vector2.zero); vh.AddVert(a + nrm, c, Vector2.zero);
            vh.AddVert(b + nrm, c, Vector2.zero); vh.AddVert(b - nrm, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        void Box(VertexHelper vh, Vector2 c, float half, Color col) => Line(vh, c - new Vector2(half, 0f), c + new Vector2(half, 0f), half * 2f, col);

        void Ring(VertexHelper vh, Vector2 c, float r, float w, Color col, bool fill)
        {
            const int K = 20;
            for (int k = 0; k < K; k++)
            {
                float a0 = k * Mathf.PI * 2f / K, a1 = (k + 1) * Mathf.PI * 2f / K;
                var p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
                var p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
                if (fill) { int i = vh.currentVertCount; vh.AddVert(c, col, Vector2.zero); vh.AddVert(p0, col, Vector2.zero); vh.AddVert(p1, col, Vector2.zero); vh.AddTriangle(i, i + 1, i + 2); }
                else Line(vh, p0, p1, w, col);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (route == null || route.Count < 2) return;
            float k = size / 400f;
            for (int i = 0; i + 1 < route.Count; i++) Line(vh, route[i], route[i + 1], 6f * k + 2f, Paper);   // a white halo over the streets
            for (int i = 0; i + 1 < route.Count; i++) Line(vh, route[i], route[i + 1], 3.2f * k + 1f, Ink);
            if (loop) Line(vh, route[route.Count - 1], route[0], 3.2f * k + 1f, Ink);
            foreach (var r in rings) { Ring(vh, r, 12f, 0f, Paper, true); Ring(vh, r, 12f, 2.5f, Ink, false); }
            Box(vh, start, 9f, Ink);
            if (!loop)
            {
                Box(vh, finish, 10f, Ink);
                for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++)
                    if ((a + b) % 2 == 0) Box(vh, finish + new Vector2((a - 0.5f) * 9f, (b - 0.5f) * 9f), 4.2f, Paper);
            }
        }
    }
}
