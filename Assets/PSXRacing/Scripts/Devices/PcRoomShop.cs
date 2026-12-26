using System;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE SAME MACHINE ON TONY'S COUNTER (LAB "shoppc"; owner, 2026-12-25: "I'd also like a computer at the restaurant, so the
    /// player can view the directions, location of business, and print out (just like at home)"). Glazed tiles behind it in place
    /// of the paneling, a speckled counter under it, the menu board, the drivers' card, the order slips on the printer's lid; at
    /// the right his own phone on two pizza boxes, leaned on the tip cup. Pictures: tools/shop-room-art.py; the printer is the
    /// one from home (props).
    /// </summary>
    public sealed partial class PcRoom
    {
        /// <summary>This room is the shop, not the house.</summary>
        public readonly bool Shop;
        Material shopArt;

        void BuildShop()
        {
            var props = Pieces();
            var finish = Finish();
            var printer = Spot("Printer", new Vector3(-0.462f, 0f, 0.115f), 1.5f);
            Piece(props, "Stand", printer, Vector3.zero, finish);
            Piece(props, "Printer", printer, Vector3.up * StandH, finish);
            Lamp(Piece(props, "PrinterLamp", printer, Vector3.up * StandH, finish), new Color(0.10f, 0.62f, 0.22f));
            page = Piece(props, "Page", printer, Vector3.up * StandH, finish);
            // the slips off the pad, on its lid
            var slips = Spot("Slips", new Vector3(-0.362f, LidY, 0.262f), 0f);
            (float x, float z, float turn)[] lie = { (-0.030f, 0.012f, -11f), (0.014f, -0.006f, 7f), (-0.008f, -0.024f, -3f), (0.044f, 0.030f, 19f) };
            for (int i = 0; i < lie.Length; i++)
            {
                var q = Quad(slips, "Slip" + i, new Vector3(lie[i].x, 0.0016f + 0.0009f * i, lie[i].z), new Vector2(0.070f, 0.1575f), shopArt, Px(i * 128 + 1, 737, 126, 286));
                q.transform.localRotation = Quaternion.Euler(0f, lie[i].turn, 0f) * Quaternion.Euler(86f + i, 0f, 0f);
            }

            // ---- right: two boxes, his phone on them, leaned on the tip cup ----
            stand = Spot("PhoneStand", new Vector3(0.44f, 0f, 0f), 0f);
            Boxes(stand, new Vector3(0.060f, 0f, 0.487f), 2, BooksY * 0.5f, 21);
            var foot = new GameObject("PhoneSpot").transform;
            foot.SetParent(stand, false);
            foot.localPosition = new Vector3(0f, BooksY, PhoneZ);
            foot.localRotation = Quaternion.Euler(0f, 10f, 0f);
            phoneSeat = new GameObject("Seat").transform;
            phoneSeat.SetParent(foot, false);
            phoneSeat.localPosition = new Vector3(0f, 0.0005f, -0.006f);
            phoneSeat.localRotation = Quaternion.Euler(15f, 0f, 0f);
            handset = PhoneHandset.Make(phoneSeat);
            handset.SetLit(false);
            lcd = new PhoneLcd();
            handset.SetScreen(lcd.Picture);
            Things.Add(new Thing { id = "phone", at = foot, box = Between(-0.034f, 0f, -0.045f, 0.034f, 0.150f, 0.060f) });
            Cup(foot, new Vector3(0.004f, 0f, 0.078f), 0.030f, 0.041f, 0.108f);

            // farther out, for a wide window: what goes out next
            Boxes(root.transform, new Vector3(0.860f, 0f, 0.440f), 5, 0.044f, 5);
            Boxes(root.transform, new Vector3(-0.880f, 0f, 0.440f), 3, 0.044f, 11);
        }

        /// <summary>A pile of pizza boxes, none quite straight.</summary>
        void Boxes(Transform on, Vector3 at, int n, float thick, int seed)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < n; i++)
            {
                float dx = (float)r.NextDouble() * 0.016f - 0.008f, dz = (float)r.NextDouble() * 0.014f - 0.007f, turn = (float)r.NextDouble() * 7f - 3.5f;
                var front = Px(513, 513, 510, 62);
                Box("PizzaBox" + i, at + new Vector3(dx, thick * (i + 0.5f), dz), new Vector3(0.330f, thick - 0.0012f, 0.330f), turn, shopArt, front, front, Px(513, 1, 510, 510), on);
            }
        }

        /// <summary>A paper cup, open at the top, with some change nobody sees.</summary>
        void Cup(Transform on, Vector3 at, float foot, float rim, float high)
        {
            const int N = 40;
            var v = new List<Vector3>(); var m = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>();
            var wrap = Px(513, 577, 510, 158);
            void Skin(float inset, bool inside)
            {
                int b0 = v.Count;
                for (int i = 0; i <= N; i++)
                {
                    float a = i * Mathf.PI * 2f / N, c = Mathf.Cos(a), s = Mathf.Sin(a);
                    var n = new Vector3(c, (foot - rim) / high, s).normalized * (inside ? -1f : 1f);
                    // (the word faces the chair: its middle at the front, -z)
                    float along = Mathf.Repeat(i / (float)N + 0.5f, 1.0001f);
                    v.Add(new Vector3(c * (foot - inset), inside ? 0.004f : 0f, s * (foot - inset))); m.Add(n); u.Add(new Vector2(wrap.x + wrap.width * along, wrap.y));
                    v.Add(new Vector3(c * (rim - inset), high, s * (rim - inset))); m.Add(n); u.Add(new Vector2(wrap.x + wrap.width * along, wrap.yMax));
                    if (i == N) break;
                    int k = b0 + i * 2;
                    if (inside) t.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); else t.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
                }
            }
            Skin(0f, false);
            Skin(0.0012f, true);
            var mesh = new Mesh { name = "TipCup", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetNormals(m); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            Part(on, "TipCup", mesh, shopArt).transform.localPosition = at;
        }

        /// <summary>The drivers' card on the wall, where the calendar hangs at home.</summary>
        void DriversCard(Vector3 at, float scale)
        {
            var q = Quad(root.transform, "DriversCard", at, new Vector2(0.17f, 0.0956f) * scale, shopArt, Px(513, 737, 510, 286));
            q.transform.localRotation = Quaternion.Euler(0f, 0f, -0.9f);
            papers.Add(q);
        }

        /// <summary>What sticks to Tony's monitor: the order that waits, when the shift ends, how the day went, a number.</summary>
        internal static List<string> ShopNotes(LifeState s)
        {
            var list = new List<string>();
            var up = PizzaRun.Waiting;
            if (up != null) list.Add("UP NEXT:\n" + (up.address.Length > 0 && up.special ? "ASK TONY" : up.name.ToUpperInvariant()));
            int start = s != null ? WorkSchedule.StartAt(s, s.day, s.slotIndex) : -1;
            if (start >= 0) list.Add("SHIFT\n" + WorkSchedule.HoursLine(start).ToUpperInvariant());
            int done = 0;
            foreach (var o in PizzaRun.Orders) if (o.state == PizzaRun.OrderState.Done) done++;
            if (done > 0) list.Add(done + " OUT,\n" + (done == 1 ? "1 HAPPY" : done + " HAPPY") + "\nTODAY");
            var tow = list.Count < 3 ? Places.ById("tow") : null;
            if (tow != null) list.Add("TOW TRUCK\n" + tow.phone);
            return list;
        }

        void WriteShop(LifeState s)
        {
            bool printed = false;
            if (s != null && s.prints != null) foreach (var p in s.prints) printed |= p != null && p.kind == "order" && p.day == s.day;
            if (page != null) page.SetActive(printed);
            restTop = s != null ? LifeRules.LogDate(s.day).ToUpperInvariant() : "";
            restWord = s != null ? LifeRules.SlotNames[Mathf.Clamp(s.slotIndex, 0, 5)].ToUpperInvariant() : "";
            if (rangAt < 0f) lcd?.Show(restTop, new[] { restWord }, "", true, false);
        }
    }
}
