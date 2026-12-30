using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    // ======================================================================
    //  THE PITS' THINGS (dragstrip145, 2026-12-26): beside a dozen of the cars along the main aisle lies what its driver brought: slicks in a
    //  stack, a gas can, a tool cart, an air compressor, a drum for the trash. Made from the owner's bought garage pack (tools/dragstrip/
    //  pitkit.py; staged by tools/drag-kit.ps1, never in the repository): without that file the pits are as they were. They stand in stalls that
    //  stayed empty next to a car, so nobody's way is any narrower; one mesh and one material for a whole place.
    // ======================================================================
    public sealed partial class DragStrip
    {
        enum Prop { Tire, Can, Compressor, Cart, Drum }
        sealed class Kit { public Vector3[][] v, n; public Vector2[][] uv; public ushort[][] idx; public Vector3[] size; }
        static Kit kit; static Material kitMat;
        const int Places = 14; const float Apart = 11f;
        /// <summary>How many places have their things (the tools).</summary>
        public static int PitPlaces { get; private set; }

        static Kit LoadKit()
        {
            if (kit != null) return kit;
            var file = Resources.Load<TextAsset>("DragStrip/Kit/drag_pit"); var tex = Resources.Load<Texture2D>("DragStrip/Kit/drag_pit"); if (file == null || tex == null) return null;
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(file.bytes)))
            {
                if (r.ReadUInt32() != 0x314B5044u) { Debug.LogWarning("[DragStrip] the pits' kit is not one"); return null; }
                int c = r.ReadInt32(); if (c < 5) return null; var k = new Kit { v = new Vector3[c][], n = new Vector3[c][], uv = new Vector2[c][], idx = new ushort[c][], size = new Vector3[c] };
                for (int i = 0; i < c; i++)
                {
                    int nv = r.ReadInt32(), ni = r.ReadInt32(); k.size[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); k.v[i] = new Vector3[nv]; k.n[i] = new Vector3[nv]; k.uv[i] = new Vector2[nv]; k.idx[i] = new ushort[ni];
                    for (int q = 0; q < nv; q++) { k.v[i][q] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); k.n[i][q] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); k.uv[i][q] = new Vector2(r.ReadSingle(), r.ReadSingle()); }
                    for (int q = 0; q < ni; q++) k.idx[i][q] = r.ReadUInt16();
                }
                kit = k;
            }
            kitMat = new Material(mats[(int)DragSite.Mat.Fascia]) { name = "DragStrip pits", hideFlags = HideFlags.DontSave, mainTexture = tex, mainTextureScale = Vector2.one }; kitMat.SetColor("_Color", Color.white);
            return kit;
        }

        /// <summary>The places: empty stalls on the main aisle with a car beside them, the nearest to his own first, none two close together. s, t, and the way to that car along s.</summary>
        internal static List<(float s, float t, int to)> PitStalls(DragSite g)
        {
            var cars = new List<Vector2>(); foreach (var c in DragCut.AllParked(g)) cars.Add(g.Strip(c.at.x, c.at.z));
            var free = new List<(float s, float t, int to)>();
            foreach (var (s, t, _) in DragCut.AisleStalls())
            {
                bool taken = false, up = false, down = false;
                foreach (var c in cars) { if (Mathf.Abs(c.y - t) > 1.2f) continue; float d = c.x - s; if (Mathf.Abs(d) < 1.6f) { taken = true; break; } if (d > 0f && d < 3.9f) up = true; if (d < 0f && d > -3.9f) down = true; }
                if (!taken && (up || down)) free.Add((s, t, up ? 1 : -1));
            }
            free.Sort((a, b) => Mathf.Abs(a.s - 150f).CompareTo(Mathf.Abs(b.s - 150f)));
            var l = new List<(float s, float t, int to)>(); foreach (var f in free) { bool near = false; foreach (var o in l) if (Mathf.Abs(o.t - f.t) < 1f && Mathf.Abs(o.s - f.s) < Apart) { near = true; break; } if (near) continue; l.Add(f); if (l.Count >= Places) break; }
            return l;
        }

        static void StandPits()
        {
            PitPlaces = 0; if (!DragCut.Parked || LoadKit() == null) return; var l = PitStalls(site);
            for (int i = 0; i < l.Count; i++) { Place(l[i].s, l[i].t, l[i].to, i); PitPlaces++; }
        }

        /// <summary>One driver's things. across: from the middle of the stall toward his car; back: toward the aisle, where his trunk is.</summary>
        static void Place(float s, float t, int to, int which)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>(); var boxes = new List<(Vector3 at, Vector3 size, float yaw)>();
            float foot = DragTree.Foot(site, s, t); var at = site.World(s, t, foot); int aisle = t > -147f ? -1 : 1; var dice = new System.Random(7411 + which * 97);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            void Put(Prop p, float across, float back, float up, float yaw, bool solid = false)
            {
                int k = (int)p; float ps = s + to * across, pt = t + aisle * back; var q = site.World(ps, pt, DragTree.Foot(site, ps, pt) + up) - at; var turn = Quaternion.Euler(0f, yaw, 0f); int o = v.Count;
                foreach (var a in kit.v[k]) v.Add(q + turn * a); foreach (var a in kit.n[k]) n.Add(turn * a); uv.AddRange(kit.uv[k]); foreach (var a in kit.idx[k]) idx.Add(o + a);
                if (solid) boxes.Add((q + Vector3.up * (0.5f * kit.size[k].y), kit.size[k], yaw));
            }
            float face = Mathf.Atan2(site.Down.x, site.Down.z) * Mathf.Rad2Deg;
            void Stack(float across, float back, int high) { for (int i = 0; i < high; i++) Put(Prop.Tire, across + R(-0.03f, 0.03f), back + R(-0.03f, 0.03f), i * kit.size[0].y * 0.99f, R(0f, 360f), i == 0); if (high > 1) { var b = boxes[boxes.Count - 1]; b.at.y += 0.5f * (high - 1) * kit.size[0].y; b.size.y *= high; boxes[boxes.Count - 1] = b; } }
            switch (which % 5)
            {
                case 0: Stack(0.45f, 1.55f, 4); Put(Prop.Can, 0.50f, 0.75f, 0f, face + R(-25f, 25f)); Put(Prop.Cart, -0.15f, -0.70f, 0f, face + 90f + R(-8f, 8f), true); break;
                case 1: Stack(0.50f, 1.20f, 2); Stack(-0.25f, 1.50f, 3); Put(Prop.Can, 0.42f, 0.42f, 0f, face + 90f + R(-20f, 20f)); Put(Prop.Can, 0.30f, 0.10f, 0f, face + 60f + R(-20f, 20f)); break;
                case 2: Put(Prop.Compressor, 0.20f, 1.35f, 0f, face + R(-30f, 30f), true); Stack(0.40f, 0.10f, 2); Put(Prop.Can, -0.35f, 0.35f, 0f, face + R(0f, 90f)); break;
                case 3: Put(Prop.Cart, 0.35f, 1.20f, 0f, face + R(-12f, 12f), true); Stack(0.45f, -0.20f, 4); Put(Prop.Drum, -0.75f, 1.70f, 0f, R(0f, 360f), true); break;
                default: Stack(0.40f, 1.45f, 3); Put(Prop.Can, -0.25f, 1.50f, 0f, face + R(-40f, 40f)); Put(Prop.Compressor, 0.10f, 0.05f, 0f, face + 180f + R(-20f, 20f), true); break;
            }
            var m = new Mesh { name = "Drag pit " + which, hideFlags = DragStrip.WithCity }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(idx, 0); m.RecalculateBounds(); m.UploadMeshData(true);
            Thing("Drag pit " + which, at, m, kitMat, true); Loose("pit things", at, v, n, uv, idx, kitMat, true);
            var solids = new GameObject("Drag pit solid") { layer = CityWorld.SolidLayer }; solids.transform.SetParent(root.transform, false); solids.transform.position = at;
            foreach (var b in boxes) { var c = new GameObject("thing") { layer = CityWorld.SolidLayer }; c.transform.SetParent(solids.transform, false); c.transform.localPosition = b.at; c.transform.localRotation = Quaternion.Euler(0f, b.yaw, 0f); c.AddComponent<BoxCollider>().size = b.size; }
            Take(solids, at, new Bounds(Vector3.zero, Vector3.one));
        }
    }
}
