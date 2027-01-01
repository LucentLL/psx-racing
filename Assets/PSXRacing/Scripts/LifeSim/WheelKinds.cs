using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHEELS THAT CAN BE BOUGHT (owner, 2026-12-30/31: the wheel shop), as keys beside the shells' own (OwnedCar.wheelKey, LifeState.wheelRack):
    ///   "@t:SHELL:COLOR"   TRACK WHEELS: the look of that shell's wheels, cast in magnesium, in one of six colors
    ///   "@w:ID:COLOR:SIZE" a wheel of its own (WheelDesign, Resources/Wheels/ID.prefab, written by Editor/WheelImport from a WHL_ folder) in a size (WheelSize),
    ///                      and Resources/Wheels/ID.txt, its card: name / price of a set in 15 x 7 / "light" or "plain" / one sentence. No code for a new one.
    ///                      WITHOUT A CARD IT IS NOT SOLD: the owner judges a wheel's shape and gives its name first. LAB "wheeldesign" shows those too.
    /// CarModelLibrary.Load knows them, so they are drawn wherever another shell's wheels are: garage, drive, race, replay. A name says the kind of wheel
    /// (owner, 12-30), never its spokes. LAB "wheelshop".
    /// </summary>
    public static class WheelKinds
    {
        public const string Track = "@t:", Own = "@w:", Folder = "Wheels/";
        public static bool Is(string key) => !string.IsNullOrEmpty(key) && key[0] == '@';
        static string Part(string key, int i) { var p = key.Split(':'); return p.Length > i ? p[i] : ""; }

        /// <summary>The colors a set is sold in; the metal under it is gray, so white is more than white.</summary>
        public static readonly (string id, string name, Color ink, Color chip)[] Paints =
        {
            ("", "AS CAST", Color.white, new Color(0.66f, 0.67f, 0.69f)), ("graphite", "GRAPHITE", new Color(0.46f, 0.47f, 0.50f), new Color(0.27f, 0.28f, 0.30f)), ("gold", "GOLD", new Color(1.20f, 0.86f, 0.38f), new Color(0.78f, 0.58f, 0.25f)),
            ("bronze", "BRONZE", new Color(0.80f, 0.53f, 0.32f), new Color(0.47f, 0.31f, 0.19f)), ("white", "WHITE", new Color(1.55f, 1.55f, 1.52f), new Color(0.93f, 0.93f, 0.91f)), ("black", "BLACK", new Color(0.20f, 0.20f, 0.21f), new Color(0.09f, 0.09f, 0.10f)),
            ("red", "CANDY RED", new Color(1.15f, 0.13f, 0.12f), new Color(0.60f, 0.07f, 0.08f)),   // (kept back for the one who never let them down)
        };
        public const int RarePaint = 6;
        /// <summary>How many colors he is shown.</summary>
        public static int Shown(LifeState s) => PlaceShops.Family(s, PlaceShops.WheelsId) ? Paints.Length : RarePaint;
        public static int PaintOf(string key) { string c = Is(key) ? Part(key, 2) : ""; for (int i = 0; i < Paints.Length; i++) if (Paints[i].id == c) return i; return 0; }
        public static string InPaint(string key, int paint) => Part(key, 0) + ":" + Part(key, 1) + ":" + Paints[Mathf.Clamp(paint, 0, Paints.Length - 1)].id + (Part(key, 3) == "" ? "" : ":" + Part(key, 3));   // (its size stays)

        // ---- the cards of the wheels that have a folder ------------------------------------------------------------------------------------
        sealed class Card { public string name, says = ""; public int price; public bool light; }
        static Dictionary<string, Card> cards;
        static Dictionary<string, Card> Cards
        {
            get
            {
                if (cards != null) return cards; cards = new Dictionary<string, Card>();
                foreach (var t in Resources.LoadAll<TextAsset>("Wheels"))
                {
                    var l = t.text.Replace("\r", "").Split('\n'); if (l.Length < 3 || !int.TryParse(l[1].Trim(), out int p)) { Debug.LogWarning("WheelKinds: the card of " + t.name + " cannot be read"); continue; }
                    cards[t.name] = new Card { name = l[0].Trim().ToUpperInvariant(), price = p, light = l[2].Trim() == "light", says = l.Length > 3 ? l[3].Trim() : "" };
                }
                return cards;
            }
        }

        /// <summary>The kinds on the wall for this car, as cast.</summary>
        public static List<string> Stock(CarSpec spec)
        {
            var l = new List<string>(); if (spec != null) l.Add(Track + CarModelLibrary.KeyFor(spec) + ":"); foreach (var c in Cards) l.Add(Own + c.Key + ":");
            if (NewOnes) foreach (var g in Resources.LoadAll<GameObject>("Wheels")) { var d = g.GetComponent<WheelDesign>(); if (d != null && !Cards.ContainsKey(d.id)) l.Add(Own + d.id + ":"); } return l;
        }
        /// <summary>LAB "wheeldesign": the wheels nobody has judged yet are on the wall too, for looking at.</summary>
        public static bool NewOnes = System.Environment.GetEnvironmentVariable("PSX_WHEELDESIGN") == "1";
        static Card CardOf(string key) => !key.StartsWith(Own) ? null : Cards.TryGetValue(Part(key, 1), out var c) ? c : WheelDesign.Get(Part(key, 1)) != null ? unnamed : null;
        static readonly Card unnamed = new Card { name = "NEW WHEEL", price = 900, light = true, says = "Cast in one piece." };
        /// <summary>The model behind a key, or null: another shell's wheels.</summary>
        public static WheelDesign DesignOf(string key) => !string.IsNullOrEmpty(key) && key.StartsWith(Own) ? WheelDesign.Get(Part(key, 1)) : null;
        public static string Name(string key) => key.StartsWith(Track) ? "TRACK WHEELS" : CardOf(key)?.name ?? "WHEELS";
        public static string Says(string key) => key.StartsWith(Track) ? "The look of your own, cast in magnesium." : CardOf(key)?.says ?? "";
        /// <summary>Lighter than what a car leaves the factory with: the weight the part TRACK WHEELS takes off.</summary>
        public static bool Light(string key) => Is(key) && (key.StartsWith(Track) || (CardOf(key)?.light ?? false));
        /// <summary>What a set does to this car on the road, its size or its lighter metal.</summary>
        public static WheelSize.Effect EffectOf(CarSpec spec, string key)
        {
            if (WheelSize.Read(key, out var z)) return WheelSize.On(spec, z, Light(key)); var e = new WheelSize.Effect { gripF = 1f, gripR = 1f, wetF = 1f, wetR = 1f, pull = 1f }; if (spec != null && Light(key)) e.kg = CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels))) - spec.kg; return e;
        }
        /// <summary>A set of four for this car, on the car: the track wheels cost what they cost everywhere.</summary>
        public static int Tag(LifeState s, OwnedCar car, CarSpec spec, string key)
        {
            if (!key.StartsWith(Track)) { var c = CardOf(key); return c == null ? 0 : WheelSize.Read(key, out var z) ? WheelSize.Price(c.price, z) : c.price; }
            var o = Upgrades.OfferFor(s, car, spec, Upgrades.Mod.TrackWheels); return o.price + o.labor;
        }

        // ---- the drawn thing ---------------------------------------------------------------------------------------------------------------
        /// <summary>The wheel as it is cast: its shape and its sheet.</summary>
        public static bool Cast(string key, out Mesh mesh, out Material mat)
        {
            mesh = null; mat = null;
            if (!Is(key)) { var d = CarModelLibrary.Load(key); mesh = d != null ? d.wheelMesh : null; mat = CarModelLibrary.WheelMaterial(d); }
            else if (key.StartsWith(Track)) { var of = CarModelLibrary.Load(Part(key, 1)); mesh = of != null ? of.wheelMesh : null; mat = CarModelLibrary.WheelMaterial(of); }
            else if (DesignOf(key) is WheelDesign own) { mesh = own.Build(new WheelSize.Axle(17, 16, 0), 225, 640f, false); mat = own.hd; }   // (as it hangs on the wall)
            else { var go = Resources.Load<GameObject>(Folder + Part(key, 1)); var f = go != null ? go.GetComponentInChildren<MeshFilter>(true) : null; if (f != null) { mesh = f.sharedMesh; mat = f.GetComponent<MeshRenderer>()?.sharedMaterial; } }
            if (mesh == null || mat == null) return false; PSXTexDecode.Stamp(mat); return true;
        }
        /// <summary>Its sheet in this color (the tire stays black). Null: this sheet cannot be dyed, its material is tinted.</summary>
        static RenderTexture Dyed(Material mat, Color ink, Texture mask = null)
        {
            var from = mat.mainTexture; var sh = Shader.Find("PSX/ShopRoom"); if (from == null || sh == null || !sh.isSupported || mat.HasProperty(PSXTexDecode.MainTexRawId) && mat.GetFloat(PSXTexDecode.MainTexRawId) > 0.5f || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var rt = new RenderTexture(Mathf.Min(2048, from.width), Mathf.Min(2048, from.height), 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Wheel sheet", hideFlags = HideFlags.HideAndDontSave, useMipMap = true, autoGenerateMips = true, filterMode = from.filterMode, wrapMode = from.wrapMode, anisoLevel = from.anisoLevel };
            var m = new Material(sh); m.SetVector("_Ink", new Vector4(ink.r, ink.g, ink.b, 1f)); m.SetFloat("_ByMask", mask != null ? 1f : 0f); if (mask != null) m.SetTexture("_Mask", mask); Graphics.Blit(from, rt, m, 1); Kill(m); return rt;
        }
        // the sheets of the shop's own wheels, by design, color and light or not: the size changes the mesh only
        static readonly Dictionary<string, Material> sheets = new Dictionary<string, Material>();
        static string SheetKey(string key, bool light) => Part(key, 1) + ":" + Paints[PaintOf(key)].id + (light ? ":low" : "");
        /// <summary>The material a wheel of the shop's own wears in the color of its key. Kept until nobody wears or stores that color.</summary>
        public static Material Sheet(string key, bool light)
        {
            var d = DesignOf(key); if (d == null) return null; string k = SheetKey(key, light); if (sheets.TryGetValue(k, out var m) && m != null) return m; var from = light ? d.low : d.hd; if (from == null) return null;
            m = new Material(from) { name = "Wheel " + k, hideFlags = HideFlags.HideAndDontSave }; int paint = PaintOf(key); var rt = paint > 0 ? Dyed(from, Paints[paint].ink, light ? d.maskLow : d.maskHd) : null; if (rt != null) m.mainTexture = rt; CarHD.KeepOwn(m); sheets[k] = m; return m;
        }
        static readonly Dictionary<string, CarModelDef> made = new Dictionary<string, CarModelDef>();
        /// <summary>He has left the shop: the colors he only looked at go, those somebody wears or stores stay.</summary>
        public static void Forget(LifeState s)
        {
            var worn = new HashSet<string>(); if (s != null) { foreach (var k in s.wheelRack) if (DesignOf(k) != null) { worn.Add(SheetKey(k, false)); worn.Add(SheetKey(k, true)); } foreach (var c in s.cars) if (c != null && DesignOf(c.wheelKey) != null) { worn.Add(SheetKey(c.wheelKey, false)); worn.Add(SheetKey(c.wheelKey, true)); } }
            foreach (var k in new List<string>(sheets.Keys)) if (!worn.Contains(k)) { var m = sheets[k]; sheets.Remove(k); if (m == null) continue; if (m.mainTexture is RenderTexture r) { r.Release(); Kill(r); } Kill(m); }
            var all = new List<string>(made.Keys); foreach (var k in all)
            {
                if (s != null && (s.wheelRack.Contains(k) || s.cars.Exists(c => c != null && c.wheelKey == k))) continue; var d = made[k]; made.Remove(k); CarModelLibrary.Drop(k); if (d == null) continue;
                if (d.wheelMaterial != null && DesignOf(k) == null) { if (d.wheelMaterial.mainTexture is RenderTexture rt) { rt.Release(); Kill(rt); } Kill(d.wheelMaterial); } Kill(d.gameObject);
            }
            WheelDesign.Forget(Meshes());
        }
        /// <summary>The meshes the kept sets are drawn with.</summary>
        static HashSet<Mesh> Meshes() { var h = new HashSet<Mesh>(); foreach (var d in made.Values) if (d != null && d.wheelMesh != null) h.Add(d.wheelMesh); return h; }
        static void Kill(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        /// <summary>The shell that carries this wheel, as CarModelLibrary hands out any other shell's; null: it is not in this build.</summary>
        internal static CarModelDef Def(string key)
        {
            if (DesignOf(key) != null) return Shop(key); string name = Name(key); int paint = PaintOf(key); if (!Cast(key, out var mesh, out var mat)) { Debug.LogWarning("WheelKinds: no wheel for '" + key + "'"); return null; }
            var own = new Material(mat) { name = "Wheel " + key, hideFlags = HideFlags.HideAndDontSave }; var sheet = paint > 0 ? Dyed(mat, Paints[paint].ink) : null; if (sheet != null) { own.mainTexture = sheet; if (CarHD.OriginalOf(mat.mainTexture) != mat.mainTexture) CarHD.KeepOwn(own); }   // (dyed from the HD sheet: its normal and roughness maps stay)
            else if (own.HasProperty("_Color")) { var c = own.color; var k = Paints[paint].ink; own.color = new Color(c.r * k.r, c.g * k.g, c.b * k.b, c.a); }
            var o = new GameObject("Wheel " + key) { hideFlags = HideFlags.HideAndDontSave }; o.SetActive(false); var d = o.AddComponent<CarModelDef>(); d.key = key; d.displayName = Part(key, 2) == Used ? name + ", USED" : paint == 0 ? name : name + ", " + Paints[paint].name; d.wheelMesh = mesh; d.wheelMaterial = own; made[key] = d; return d;
        }

        /// <summary>The shop's own wheel as a shell that carries it: the mesh as on the wall, its color, and the size in its name.</summary>
        static CarModelDef Shop(string key)
        {
            if (!Cast(key, out var mesh, out _)) return null; var o = new GameObject("Wheel " + key) { hideFlags = HideFlags.HideAndDontSave }; o.SetActive(false); var d = o.AddComponent<CarModelDef>(); d.key = key; int paint = PaintOf(key);
            d.displayName = Name(key) + (paint == 0 ? "" : ", " + Paints[paint].name) + (WheelSize.Read(key, out var z) ? ", " + WheelSize.Short(z) : "");
            d.wheelMesh = mesh; d.wheelMaterial = Sheet(key, false); made[key] = d; return d;
        }

        // ---- on a car ----------------------------------------------------------------------------------------------------------------------
        /// <summary>What the car wears, named as it is sold: a car with the part TRACK WHEELS wears those.</summary>
        public static string Worn(OwnedCar car, string key) => PlaceShops.WheelsOn && !Is(key) && Upgrades.HasMod(car, Upgrades.Mod.TrackWheels) ? Track + key + ":" : key;
        /// <summary>The key as the car keeps it, and the weight that goes with it. Old sets of shells say nothing about weight and change none.</summary>
        public static void Wear(OwnedCar car, CarSpec spec, string key, string had)
        {
            string own = CarModelLibrary.KeyFor(spec); car.wheelKey = key == own || key == Track + own + ":" ? "" : key;
            if (Is(key) || Is(had)) Upgrades.SetMod(car, Upgrades.Mod.TrackWheels, Light(key) && !WheelSize.Has(key));   // (a set with a size brings its own weight)
        }

        // ---- what they pay for one (owner, 12-31: "And to be able to sell wheels to it") --------------------------------------------------------
        /// <summary>One set in his storage, with the scratches it went there with.</summary>
        public sealed class Stored { public string key; public RackRash rash; public int offer; public int Scratched => rash != null && rash.rows != null ? rash.rows.Count : 0; }
        public static List<Stored> Mine(LifeState s)
        {
            var l = new List<Stored>(); if (s == null) return l; var seen = new Dictionary<string, int>();
            foreach (var k in s.wheelRack)
            {
                seen.TryGetValue(k, out int n); seen[k] = n + 1; var r = s.rackRash != null ? s.rackRash.FindAll(x => x != null && x.key == k && x.rows != null) : null;
                var t = new Stored { key = k, rash = r != null && n < r.Count ? r[n] : null }; t.offer = Offer(s, t); l.Add(t);
            }
            return l;
        }
        /// <summary>The track wheels off the salvage yard's shelf, which cost a fraction of new: they are the same wheels, and known for what they are.</summary>
        public const string Used = "used";
        public const int TrackOffer = 450, UsedOffer = 100;
        static Dictionary<string, int> cheapest;
        /// <summary>What a shell's own set is worth is by the cheapest car that leaves the factory on it: always well under what the yard asks for a set (Shells.WheelSetPrice).</summary>
        static int FactoryOffer(string shell)
        {
            if (cheapest == null) { cheapest = new Dictionary<string, int>(); foreach (var c in CarCatalog.All) { string k = CarModelLibrary.KeyFor(c); if (!cheapest.TryGetValue(k, out int p) || c.price < p) cheapest[k] = c.price; } }
            return Mathf.RoundToInt(0.30f * Shells.WheelSetPrice(new OwnedCar { catalogPrice = cheapest.TryGetValue(shell, out int low) ? low : 0 }));
        }
        /// <summary>A little more for the one who brings their lunch on time (the part he gets off new ones), less for every scratched rim.</summary>
        public static int Offer(LifeState s, Stored t)
        {
            float b = !Is(t.key) ? FactoryOffer(t.key) : t.key.StartsWith(Track) ? Part(t.key, 2) == Used ? UsedOffer : TrackOffer : WheelSize.Read(t.key, out var z) ? WheelSize.Price(CardOf(t.key)?.price ?? 0, z) * WheelSize.UsedShare(z) : (CardOf(t.key)?.price ?? 0) * 0.5f;
            float more = Mathf.Clamp(1f - Relations.Price(s, PlaceShops.WheelsId, 1000) / 1000f, 0f, 0.15f), less = 0f; if (t.rash != null && t.rash.rows != null) foreach (var f in t.rash.rows) less += 0.05f * Mathf.Clamp(Mathf.Round(f.stage), 1f, 3f);
            return Mathf.FloorToInt(b * (1f + more) * (1f - Mathf.Min(0.4f, less)) / 5f) * 5;
        }
        /// <summary>Why they do not take this set now, in capitals; null: they do. What is on a car is not in storage, so a car never stands there without.</summary>
        public static string NoSale(LifeState s, Stored t)
        {
            if (s == null || t == null || !s.wheelRack.Contains(t.key) || t.rash != null && !s.rackRash.Contains(t.rash)) return "NOT IN YOUR STORAGE";
            return !PlaceShops.Here(s, PlaceShops.WheelsId) ? "PAID AT THE COUNTER" : Offer(s, t) <= 0 ? "THEY DO NOT TAKE IT" : null;
        }
        /// <summary>The car at home that would be left with nothing to put on it, or null.</summary>
        public static OwnedCar LeavesBare(LifeState s, Stored t = null)
        {
            var bare = s.cars.FindAll(c => c != null && c.noWheels); if (bare.Count == 0) return null; if (bare.Count >= s.wheelRack.Count) return bare[0]; if (t == null) return null;
            var rest = new List<string>(s.wheelRack); rest.Remove(t.key); return bare.Find(c => !rest.Exists(k => WheelSets.NoFit(CarCatalog.Get(c), k) == null));   // (a set that does not go on it is none)
        }
        /// <summary>Sold: the set, its scratches and nothing else are gone for good. The reason it was not, or null.</summary>
        public static string Sell(LifeState s, Stored t)
        {
            string no = NoSale(s, t); if (no != null) return no; int p = Offer(s, t); s.wheelRack.Remove(t.key); if (t.rash != null) s.rackRash.Remove(t.rash); s.money += p;
            if (s.calendarLog != null) s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": sold a set of wheels (" + WheelSets.Label(t.key).ToLowerInvariant() + ") to Rolling Stock - " + MenuKit.Money(p)); return null;
        }
        /// <summary>A car whose own wheels he took off is not sold on its stands: what is missing would be paid for twice. (A shell that came without goes as it came.)</summary>
        public static string NoCarSale(OwnedCar car) => car != null && car.noWheels && (car.wheelsTaken || !Shells.StillDead(car)) ? "put a set of wheels on it first" : null;
        /// <summary>The part TRACK WHEELS goes on (LifeRules): from the yard they are a used set. True: done here.</summary>
        public static bool Fitted(LifeState s, OwnedCar car, CarSpec spec, bool used)
        {
            if (!PlaceShops.WheelsOn || spec == null) return false; string had = WheelSets.Current(car, spec); if (Is(had)) return false; string key = Track + had + ":" + (used ? Used : "");
            if (car.noWheels) { s.wheelRack.Add(key); return true; }   // (they came while it stood on stands: in storage with the others)
            if (!used) return false; car.wheelKey = key; Upgrades.SetMod(car, Upgrades.Mod.TrackWheels, true); return true;
        }

        // ---- at the counter ----------------------------------------------------------------------------------------------------------------
        /// <summary>His car stands outside (he came in it, and it has wheels to take off).</summary>
        public static bool CarHere(LifeState s) => Town.TownReturn.Pending && PlaceShops.Here(s, PlaceShops.WheelsId) && s.ActiveCar != null && !s.ActiveCar.noWheels;
        public static int Price(LifeState s, OwnedCar car, CarSpec spec, string key) => Relations.Price(s, PlaceShops.WheelsId, Tag(s, car, spec, key));
        /// <summary>Putting on a set he brought from his garage.</summary>
        public const int MountFee = 40;

        public static string No(LifeState s, OwnedCar car, CarSpec spec, string key, bool his)
        {
            if (s == null || car == null || spec == null || (his ? !s.wheelRack.Contains(key) : Tag(s, car, spec, key) <= 0)) return "NOT FOR SALE";
            if (!his && PaintOf(key) >= Shown(s)) return "NOT FOR SALE";
            if (!PlaceShops.Here(s, PlaceShops.WheelsId)) return "PAID AT THE COUNTER";
            if (!car.noWheels && WheelSets.Current(car, spec) == key) return "ON YOUR CAR NOW"; if (WheelSets.NoFit(spec, key) != null) return "DOES NOT GO ON";
            if (his && !CarHere(s)) return "YOUR CAR IS AT HOME"; int p = his ? MountFee : Price(s, car, spec, key); return s.money < p ? MenuKit.Money(p - s.money) + " SHORT" : null;
        }
        /// <summary>Paid. They put it on the car if it is here, and the old set goes to STORED WHEELS; else the new one does. The reason it was not, or null.</summary>
        public static string Buy(LifeState s, OwnedCar car, CarSpec spec, string key, bool his)
        {
            string no = No(s, car, spec, key, his); if (no != null) return no; int p = his ? MountFee : Price(s, car, spec, key); s.money -= p; if (!his) s.wheelRack.Add(key); bool on = CarHere(s); if (on) WheelSets.Fit(s, car, spec, key, !his);
            if (s.calendarLog != null) s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": " + (his ? "had " : "bought ") + WheelSets.Label(key).ToLowerInvariant() + (his ? " put on" : "") + " at Rolling Stock - " + MenuKit.Money(p)); return null;
        }
    }
}
