using System.Collections.Generic;
using PSXRacing.LifeSim;
using PSXRacing.Town;
using UnityEngine;

namespace PSXRacing.People
{
    // The town: Tony's Pizza, and the meet on the Eastside lot on Friday and Saturday nights.
    public sealed partial class PeopleLife
    {
        void StandInTown(TownWorld w)
        {
            if (w.pizzaHooks != null && w.pizzaHooks.Length > 0) StandAtTonys(w);
            if (w.meetSpots != null && w.meetSpots.Length > 0) StandAtMeet(w);
        }

        // ---- Tony's ----------------------------------------------------------------------------------------------------------------------
        // Places measured in the shop's own model (PeopleProbe, 2026-12-30), as offsets from the shop object with its door to the north: x to the
        // right when you come IN is negative. The counter's back edge is at z 1.37, the opening to the kitchen at z -0.4.
        static readonly Quaternion ShopTurn = Quaternion.Euler(0f, 90f, 0f);

        void StandAtTonys(TownWorld w)
        {
            var shop = GameObject.Find("Pizzeria"); if (shop == null) return;
            var like = LitOf(shop); var shade = Shade(); int day = LifeSimManager.State != null ? LifeSimManager.State.day : 1;
            InShop(shop.transform, PeopleCast.Job(PeopleCast.Clerk), PeopleKit.Stand, 2.64f, 0.88f, 4f, like, shade, day, "clerk");
            InShop(shop.transform, PeopleCast.Cook, PeopleKit.Hips, 3.66f, -2.45f, 30f, like, shade, day, "cook");
            // Guests from noon to the evening: one waits at the glass case, two stand and talk by the drinks. The aisle from the door to the counter,
            // the benches and the player's own place at the counter stay free.
            int slot = LifeSimManager.State != null ? LifeSimManager.State.slotIndex : 2;
            if (slot < 2 || slot > 4) return;
            InShop(shop.transform, PeopleCast.Rider, PeopleKit.Fold, 4.35f, 2.95f, 196f, like, shade, day, "rider");
            var guests = PeopleCast.Shuffled(PeopleCast.Guests, day);
            InShop(shop.transform, guests[0], PeopleKit.Talk, 0.72f, 3.30f, 78f, like, shade, day, "guest");
            InShop(shop.transform, guests[1], PeopleKit.Stand, 1.52f, 3.52f, -108f, like, shade, day, "guest");
        }

        /// <param name="x">Meters east of the shop object.</param>
        /// <param name="z">Meters north of it (toward the door).</param>
        /// <param name="yaw">Where he looks: 0 = to the door, 90 = east.</param>
        void InShop(Transform shop, int id, int kind, float x, float z, float yaw, Material like, Material shade, int day, string role)
        {
            var turn = shop.rotation * Quaternion.Inverse(ShopTurn); var at = shop.position + turn * new Vector3(x, 0f, z);
            at.y = Floor(at + Vector3.up * 0.5f, 1.2f, shop.position.y + 0.035f);
            var f = PeopleKit.Load(id); Person.Put(root.transform, f, kind, at, turn * Quaternion.Euler(0f, yaw, 0f), like, shade, day, role);
        }

        // ---- the meet --------------------------------------------------------------------------------------------------------------------
        // Groups round a car, where one walks past them: at the nose and the open front corner, beside a door. Measured from the car that stands there,
        // in its stall's own frame (nose = +z). Nobody stands more than LaneM out of the stalls: the aisle is for the cars.
        /// <summary>Half a person, sleeves and all; the least gap to a car's side; how far past the stall's end a foot may be; two people who do not talk.</summary>
        public const float BodyM = 0.27f, CarGapM = 0.10f, LaneM = 0.30f, ApartM = 0.70f;
        const float StallHalfL = 2.7f, GroupsApartM = 5.5f;

        /// <summary>One place of a group: across from the car's side (or, with nose, across from its middle), along from its nose, where he looks, his loop.</summary>
        readonly struct Place
        {
            public readonly bool nose; public readonly float x, z, lookX, lookZ; public readonly int kind;
            public Place(bool nose, float x, float z, float lookX, float lookZ, int kind) { this.nose = nose; this.x = x; this.z = z; this.lookX = lookX; this.lookZ = lookZ; this.kind = kind; }
        }
        // (x from the car's side outward, z from the nose forward; what he looks at: the same measures. nose: x from the middle)
        static readonly Place[][] Groups =
        {
            // three at one car: one before the hood, one at the open corner, one beside the fender on the other side
            new[] { new Place(true, 0.25f, 0.42f, 0.0f, -1.2f, PeopleKit.Hips), new Place(false, 0.46f, 0.10f, -0.9f, -0.9f, PeopleKit.Fold), new Place(false, -0.44f, -0.95f, 0.9f, -0.7f, PeopleKit.Stand) },
            // two in talk at the front corner
            new[] { new Place(false, 0.48f, 0.12f, 0.44f, -1.0f, PeopleKit.Talk), new Place(false, 0.44f, -0.92f, 0.48f, 0.2f, PeopleKit.Fold) },
            // the owner beside his fender, looking out at who comes by, and one who looks at the hood
            new[] { new Place(false, 0.46f, -0.75f, 1.0f, 2.6f, PeopleKit.Fold), new Place(true, -0.30f, 0.42f, 0.1f, -1.3f, PeopleKit.Stand) },
            // two in talk beside the door
            new[] { new Place(false, 0.46f, -1.35f, 0.46f, -2.4f, PeopleKit.Talk), new Place(false, 0.46f, -2.38f, 0.46f, -1.2f, PeopleKit.Hips) },
            // one alone at his car's corner
            new[] { new Place(false, 0.45f, -0.35f, 1.4f, 2.4f, PeopleKit.Fold) },
        };

        void StandAtMeet(TownWorld w)
        {
            // (the regular meet on its two nights, and a club's own meet, which may be by day: whatever cars the lot has now)
            var s = LifeSimManager.State; if (s == null || !CarMeets.LotLiveNow(s)) return;
            // Nobody stands in the rain or in snow. (Showers that only may come count: people do not vanish before his eyes.)
            var sky = Seasons.FallWeather; if (sky == Weather.Rain || sky == Weather.Snow) return;
            var shade = Shade(); var who = PeopleCast.Shuffled(PeopleCast.Meet, s.day * 31 + 7); int next = 0;
            var cars = new List<(Transform spot, Bounds box)>(); foreach (var t in w.meetSpots) { var c = t != null ? t.Find("Shell") : null; if (c != null) cars.Add((t, CarBox(t, c))); }
            if (cars.Count == 0) return;
            // from the way in outward: the first group stands where he comes past first
            Vector3 gate = Vector3.zero; foreach (var t in w.meetSpots) if (t != null) gate += t.position / w.meetSpots.Length; gate.z -= 9f;
            cars.Sort((p, q) => (p.spot.position - gate).sqrMagnitude.CompareTo((q.spot.position - gate).sqrMagnitude));
            var here = new List<Vector3>(); var mids = new List<Vector3>(); int kindOf = 0;
            for (int pass = 0; pass < 2 && next < who.Count; pass++)
                foreach (var (spot, box) in cars)
                {
                    if (next >= who.Count) break;
                    var nose = spot.TransformPoint(new Vector3(0f, 0f, box.max.z)); bool near = false; foreach (var m in mids) if ((m - nose).sqrMagnitude < GroupsApartM * GroupsApartM) { near = true; break; }
                    if (near) continue;
                    // the group whose turn it is, on the side that is open; else the next that fits here
                    for (int g = 0; g < Groups.Length; g++)
                    {
                        var set = Groups[(kindOf + g) % Groups.Length]; if (set.Length > who.Count - next || pass == 0 && set.Length < 2) continue;
                        var at = Fit(set, 1f, spot, box, cars, here) ?? Fit(set, -1f, spot, box, cars, here); if (at == null) continue;
                        for (int i = 0; i < set.Length; i++, next++)
                        {
                            var p = at[i].at; p.y = Floor(p + Vector3.up * 0.6f, 1.5f, spot.position.y); here.Add(p);
                            Person.Put(root.transform, PeopleKit.Load(who[next]), set[i].kind, p, Quaternion.LookRotation(at[i].look), w.blockMaterial, shade, s.day * 100 + next, "meet");
                        }
                        mids.Add(nose); kindOf += g + 1; break;
                    }
                }
        }

        /// <summary>The car as it stands there, in its stall's frame.</summary>
        static Bounds CarBox(Transform spot, Transform shell)
        {
            var b = new Bounds(); bool any = false;
            foreach (var f in shell.GetComponentsInChildren<MeshFilter>())
            {
                var r = f.GetComponent<MeshRenderer>(); if (f.sharedMesh == null || r == null || r.sharedMaterial == null || r.sharedMaterial.shader.name == "PSX/Shadow") continue;
                var m = f.sharedMesh.bounds; var to = spot.worldToLocalMatrix * f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++) { var q = to.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))); if (any) b.Encapsulate(q); else { b = new Bounds(q, Vector3.zero); any = true; } }
            }
            return any ? b : new Bounds(new Vector3(0f, 0.6f, 0f), new Vector3(1.75f, 1.3f, 4.4f));
        }

        /// <summary>The group's places at this car, or null when one of them is taken: by a car, a wall, a post, somebody else, or it lies in the aisle.</summary>
        static (Vector3 at, Vector3 look)[] Fit(Place[] set, float side, Transform spot, Bounds box, List<(Transform spot, Bounds box)> cars, List<Vector3> here)
        {
            var got = new (Vector3 at, Vector3 look)[set.Length];
            for (int i = 0; i < set.Length; i++)
            {
                var o = set[i]; float X(float x, bool nose) => nose ? box.center.x + side * x : x >= 0f ? box.center.x + side * (box.extents.x + x) : box.center.x - side * (box.extents.x - x);
                var l = new Vector3(X(o.x, o.nose), 0f, box.max.z + o.z); if (o.nose) l.z = Mathf.Max(l.z, box.max.z + CarGapM + BodyM);
                if (l.z > StallHalfL + LaneM) return null;
                var look = new Vector3(o.nose ? box.center.x + side * o.lookX : box.center.x + (o.x >= 0f ? side : -side) * (box.extents.x + o.lookX), 0f, box.max.z + o.lookZ) - l; if (o.kind == PeopleKit.Talk || i > 0 && set[i - 1].kind == PeopleKit.Talk) look.x *= 0.35f;
                var at = spot.TransformPoint(l);
                foreach (var c in cars)
                {
                    var q = c.spot.InverseTransformPoint(at); float dx = Mathf.Max(0f, Mathf.Abs(q.x - c.box.center.x) - c.box.extents.x), dz = Mathf.Max(0f, Mathf.Abs(q.z - c.box.center.z) - c.box.extents.z);
                    if (dx * dx + dz * dz < (BodyM + CarGapM) * (BodyM + CarGapM)) return null;
                }
                foreach (var h in here) if ((new Vector2(h.x, h.z) - new Vector2(at.x, at.z)).magnitude < ApartM) return null;
                for (int j = 0; j < i; j++) if ((new Vector2(got[j].at.x, got[j].at.z) - new Vector2(at.x, at.z)).magnitude < ApartM) return null;
                if (Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.5f, BodyM, ~(1 << 2), QueryTriggerInteraction.Ignore)) return null;
                got[i] = (at, spot.TransformDirection(look));
            }
            return got;
        }

        // ----------------------------------------------------------------------------------------------------------------------------------
        static float Floor(Vector3 from, float reach, float otherwise) =>
            Physics.Raycast(from, Vector3.down, out var hit, reach, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.point.y : otherwise;

        /// <summary>A solid material of the place, the one its people are drawn like.</summary>
        static Material LitOf(GameObject place)
        {
            foreach (var r in place.GetComponentsInChildren<MeshRenderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.shader != null && m.shader.name == "PSX/Lit" && m.renderQueue <= 2450 && m.GetFloat("_Cutoff") < 0.01f && m.GetFloat("_Emission") < 0.01f && m.GetFloat("_Cull") > 1.5f) return m;
            return null;
        }
    }
}
