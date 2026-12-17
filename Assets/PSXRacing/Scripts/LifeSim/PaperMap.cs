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
            bool Free(Rect r) { foreach (var o in labels) if (o.Overlaps(r)) return false; labels.Add(r); return true; }
            Word(g.loop ? "START / FINISH" : "START", g.start + new Vector2(0f, 22f), 18, true, TextAnchor.MiddleCenter, 200f);
            labels.Add(new Rect(g.start.x - 80f, g.start.y + 10f, 160f, 24f));
            if (!g.loop) { Word("FINISH", g.finish + new Vector2(0f, -22f), 18, true, TextAnchor.MiddleCenter, 120f); labels.Add(new Rect(g.finish.x - 50f, g.finish.y - 34f, 100f, 24f)); }
            if (def.IsCityRace && !string.IsNullOrEmpty(def.cityRoute))
            {
                var ch = PSXRacing.CheckpointFile.ChainFor(PSXRacing.CheckpointFile.Load(def.cityRoute), def.Reversed);
                if (ch != null && ch.cps != null)
                {
                    n = ch.loop != 0 ? ch.cps.Length : ch.cps.Length - 1;
                    for (int i = 0; i < n; i++)
                    {
                        var c = ch.cps[i];
                        var at = L(c.x, c.z);
                        g.rings.Add(at);
                        Word((i + 1).ToString(), at, 17, true, TextAnchor.MiddleCenter, 30f);
                        labels.Add(new Rect(at.x - 12f, at.y - 12f, 24f, 24f));
                    }
                    for (int i = 0; i < n; i++)
                    {
                        var c = ch.cps[i];
                        if (string.IsNullOrEmpty(c.name)) continue;
                        var at = g.rings[i];
                        float tw = c.name.Length * 9.5f + 8f;
                        var r = new Rect(at.x + 14f, at.y - 11f, tw, 22f);
                        if (r.xMax > s * 0.5f || r.yMin < -s * 0.5f || r.yMax > s * 0.5f || !Free(r)) continue;
                        Word(c.name.ToUpperInvariant(), new Vector2(at.x + 14f, at.y), 17, false, TextAnchor.MiddleLeft, tw);
                    }
                }
            }
            MenuKit.Label(ground, "N", 18, new Vector2(1f, 1f), new Vector2(-10f, -6f), TextAnchor.MiddleRight, Ink, 30f, height: 26f, bold: true)
                .rectTransform.pivot = new Vector2(1f, 1f);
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
