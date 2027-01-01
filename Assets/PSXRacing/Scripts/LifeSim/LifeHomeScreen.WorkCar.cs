using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHICH CAR IS IT FOR (life152; the owner, 2026-12-31, slide 7: "I sent this car to Delmar Auto for max upgrades, $65,000 ... and
    /// there are no upgrades installed": they were on his other Chevrolet, which stood at the shop while he called).
    ///
    /// The order page and the phone say whose order it is by name AND picture before anything is paid, with a way to another car
    /// ("workcar", a card a car); a list that was made for the wrong one goes over to the other. The pictures are stills of his own
    /// cars, in their own paint, taken by a turntable of their own (the page's one keeps the car it shows), one a frame.
    /// </summary>
    public partial class LifeHomeScreen
    {
        // ---------------- the pictures ----------------

        CarViewer photoViewer;
        readonly Dictionary<string, KeyValuePair<string, RenderTexture>> carPhotos = new Dictionary<string, KeyValuePair<string, RenderTexture>>();
        static readonly Color PhotoBg = new Color(0.14f, 0.13f, 0.21f, 1f);   // (the turntable's own ground: the picture has no edge in its frame)

        static string PhotoLook(OwnedCar car, CarSpec spec) =>
            Paint.SkinFor(car) + "|" + car.wheelKey + "|" + car.noWheels + "|" + (car.faults != null ? car.faults.Count : 0) + "|" + Mathf.RoundToInt(car.carHP);

        /// <summary>His car as it looks today; null when it has not been taken yet (<paramref name="take"/> takes it now) or has no model.</summary>
        internal Texture CarPhotoOf(OwnedCar car, bool take)
        {
            var spec = car != null ? CarCatalog.Get(car) : null;
            if (spec == null) return null;
            string look = PhotoLook(car, spec);
            if (carPhotos.TryGetValue(car.id, out var have))
            {
                if (have.Key == look && have.Value != null && have.Value.IsCreated()) return have.Value;
                if (!take) return have.Value != null && have.Value.IsCreated() ? have.Value : null;
                PhotoKill(have.Value);
                carPhotos.Remove(car.id);
            }
            if (!take || CarModelLibrary.LoadFor(spec) == null) return null;
            if (photoViewer == null)
            {
                var go = new GameObject("CarPhotos");
                go.transform.SetParent(transform, false);
                photoViewer = go.AddComponent<CarViewer>();
                photoViewer.RigAt = new Vector3(600f, -2000f, 0f);
            }
            var rt = photoViewer.Snapshot(car, spec);
            if (rt == null) return null;
            rt.name = "CarPhoto_" + car.id;
            rt.filterMode = FilterMode.Bilinear;
            carPhotos[car.id] = new KeyValuePair<string, RenderTexture>(look, rt);
            return rt;
        }

        static void PhotoKill(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) Destroy(rt); else DestroyImmediate(rt);
        }

        void PhotosAway()
        {
            foreach (var p in carPhotos.Values) PhotoKill(p.Value);
            carPhotos.Clear();
            StillsAway();
        }

        /// <summary>A frame with his car in it, by its left edge and top. The picture comes a frame later when it is not taken yet.</summary>
        void CarPhotoBox(Transform parent, OwnedCar car, float left, float top, float w, float h)
        {
            EvRound(parent, "PhotoBack", left, top, w, h, PhotoBg, 8f);
            var tex = CarPhotoOf(car, !Application.isPlaying);
            var img = PsPicture(parent, "CarPhoto", tex, left + 2f, top - 2f, w - 4f, h - 4f, Color.white, false);
            if (tex != null || !Application.isPlaying) return;
            var wait = img.gameObject.AddComponent<CarPhotoWait>();
            wait.take = () => { if (img != null) PsShow(img, CarPhotoOf(car, true), left + 2f, top - 2f, w - 4f, h - 4f, Color.white, false); };
        }

        // ---------------- whose order it is ----------------

        /// <summary>The page the choice of a car was opened from: "workorder" (the list goes with him) or "tune".</summary>
        string workCarFrom = "workorder";
        int workCarPage;

        /// <summary>Where the car is, and how it gets to the shop.</summary>
        string PsCarPlace(OwnedCar car, float w)
        {
            string shop = WorkOrder.ShopFor(S, car, partsCall != "" ? Places.ById(partsCall) : null)?.name ?? CarWhere.MechanicName;
            if (CarWhere.Away(S, car)) return EvFit(w, 20, false, "AT " + CarWhere.WhereName(S, car).ToUpperInvariant() + "  ·  " + CarWhere.ReadyLabel(S, car).ToUpperInvariant(), "AT " + CarWhere.WhereName(S, car).ToUpperInvariant());
            int tow = WorkOrder.TowFor(S, car);
            if (tow <= 0) return HomeMenu.On ? "IT IS HERE WITH YOU" : "AT HOME";
            return EvFit(w, 20, false, "AT HOME  ·  FOR SHOP WORK A TRUCK TAKES IT TO " + shop.ToUpperInvariant() + ", " + MenuKit.Money(tow),
                                       "AT HOME  ·  TRUCK TO " + shop.ToUpperInvariant() + ": " + MenuKit.Money(tow), "AT HOME  ·  TRUCK " + MenuKit.Money(tow));
        }

        /// <summary>The order's head: the car, its name, where it is, and the way to another. Returns the y under it.</summary>
        float PsForCar(OwnedCar car, float y)
        {
            float h = CdTight ? 66f : 84f, pw = Mathf.Round((h - 8f) * 1.6f), bw = S.cars.Count > 1 ? 190f : 0f;
            EvRound(body, "OrderCar", ColL, y, ColW, h, EvCardBg, 12f);
            CarPhotoBox(body, car, ColL + 4f, y - 4f, pw, h - 8f);
            float tx = ColL + pw + 20f, tw = ColR - tx - bw - 18f, block = 62f, t = y - (h - block) * 0.5f;
            EvLine("FOR YOUR " + car.displayName, 28, tx, t, tw, 34f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            EvLine(PsCarPlace(car, tw), 20, tx, t - 35f, tw, 26f, CarWhere.Away(S, car) ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            if (bw > 0f)
            {
                float bh = h - 22f;
                var b = PsButton("othercar", ColR - bw - 10f, y - 11f, bw, bh, 12f, PsCard, () => OpenWorkCar("workorder"));
                EvLine("ANOTHER CAR", 22, 8f - bw * 0.5f, 0f, bw - 16f, bh, MenuKit.Accent, TextAnchor.MiddleCenter, true, b.transform, PsSq);
            }
            return y - h - 10f;
        }

        void OpenWorkCar(string from)
        {
            workCarFrom = from;
            workCarPage = 0;
            tab = "workcar";
            Rebuild();
        }

        /// <summary>His cars, a card each: picture, name, where it is, and how much of the list it can have.</summary>
        void BuildWorkCar()
        {
            var mine = GarageCar;
            if (mine == null || S.cars.Count < 2) { tab = "tune"; Rebuild(); return; }
            var items = workCarFrom == "workorder" ? WorkOrder.Items(S, mine, CarCatalog.Get(mine)) : new List<WorkOrder.Item>();
            float y = PsTitle("order", "WHICH CAR IS IT FOR?", items.Count > 0 ? "WORK ORDER  >" : "PARTS  >", null);
            if (items.Count > 0)
            {
                EvLine("YOUR LIST OF " + PsJobs(items.Count) + " GOES WITH YOU. WHAT A CAR CANNOT HAVE COMES OFF IT.", 20, ColL + 4f, y, ColW - 8f, 28f, EvSilver, TextAnchor.MiddleLeft, false, null, PsSq);
                y -= 34f;
            }
            const float G = 12f, Least = 92f;
            int cols = ColW > 1000f && S.cars.Count > 4 ? 3 : 2, n = S.cars.Count;
            float room = y - PsFloor;
            int fit = Mathf.Max(1, Mathf.FloorToInt((room + G) / (Least + G))) * cols;
            if (n > fit) { room = y + (BodyH - PagerFoot); fit = Mathf.Max(1, Mathf.FloorToInt((room + G) / (Least + G))) * cols; }
            int pages = (n + fit - 1) / fit;
            workCarPage = Mathf.Clamp(workCarPage, 0, pages - 1);
            int shown = Mathf.Min(fit, n - workCarPage * fit), rows = Mathf.CeilToInt((pages > 1 ? fit : n) / (float)cols);
            float cw = (ColW - (cols - 1) * G) / cols, ch = Mathf.Clamp((room - (rows - 1) * G) / rows, Least, 150f);
            for (int i = 0; i < shown; i++)
                WorkCarCard(S.cars[workCarPage * fit + i], mine, items, ColL + (i % cols) * (cw + G), y - (i / cols) * (ch + G), cw, ch);
            ListPagerFoot(workCarPage, pages, n, shown, d => { workCarPage += d; Rebuild(); });
        }

        void WorkCarCard(OwnedCar car, OwnedCar mine, List<WorkOrder.Item> items, float x, float y, float w, float h)
        {
            var spec = CarCatalog.Get(car);
            bool on = car == mine;
            string no = spec == null ? "NO PARTS FOR IT" : CarWhere.RefuseWork(S, car, CarWhere.VenueMechanic, counter: false) != null ? "AT " + CarWhere.WhereName(S, car).ToUpperInvariant() + " NOW" : null;
            var b = PsButton("for_" + car.id, x, y, w, h, 12f, on ? PsBoxLit : PsCard, no != null ? null : (UnityEngine.Events.UnityAction)(() => WorkFor(car)));
            Transform p = b.transform;
            float l = -w * 0.5f, ph = h - 12f, pw = Mathf.Min(ph * 1.6f, w * 0.4f), tx = l + pw + 20f, tw = w - pw - 32f;
            ph = pw / 1.6f;
            CarPhotoBox(p, car, l + 6f, -(h - ph) * 0.5f, pw, ph);
            float t = -(h - 82f) * 0.5f;
            EvLine(car.displayName, 24, tx, t, tw, 30f, no != null ? PsGrey : Color.white, TextAnchor.MiddleLeft, true, p, PsSq);
            EvLine(no ?? (CarWhere.Away(S, car) ? "AT " + CarWhere.WhereName(S, car).ToUpperInvariant() : "AT HOME"), 20, tx, t - 30f, tw, 26f, no != null ? MenuKit.Bad : MenuKit.Dim, TextAnchor.MiddleLeft, false, p, PsSq);
            int can = 0;
            if (no == null) foreach (var i in items) if (on || WorkOrder.For(S, car, spec, i.line, i.to) != null) can++;
            string word = no != null ? "" : items.Count > 0 ? on ? "THE LIST IS FOR THIS ONE" : can == items.Count ? "CAN HAVE ALL OF IT" : can == 0 ? "CAN HAVE NONE OF IT" : "CAN HAVE " + can + " OF " + items.Count
                                     : on ? "THIS ONE" : "";
            if (word != "") EvLine(word, 20, tx, t - 56f, tw, 26f, on ? MenuKit.Accent : can == items.Count ? MenuKit.Good : MenuKit.Accent, TextAnchor.MiddleLeft, true, p, PsSq);
        }

        void WorkFor(OwnedCar car)
        {
            var was = GarageCar;
            int off = workCarFrom == "workorder" ? WorkOrder.Move(S, was, car) : 0;
            garageCarId = car.id;
            partStage = 0; partHow = -1; workHow = -1; workPage = 0; partRevertArmed = false;
            tab = workCarFrom;
            LifeSimManager.Save();
            Rebuild();
            if (car != was) Toast("NOW FOR THE " + PhoneTalk.CarTold(S.cars, car).ToUpperInvariant() + (off > 0 ? ". " + PsJobs(off) + " CAME OFF" : ""));
        }

        // ---------------- the paint shop on the line (life152, the owner's slide 6) ----------------
        // "I should be able to choose paint color when calling about car there". His answer ANOTHER COLOR leaves them on the line and
        // opens the paint page's own colors and sliders; THIS COLOR is the talk again, with the color in it and the price they had.

        string colorCall = "", colorCallFrom = "";
        /// <summary>The same for the house's menu, when he called on foot.</summary>
        static string PendingColorCall;

        void ColorCallOpen(Place shop, OwnedCar car)
        {
            string from = lineTab ?? (tab == "phone" ? "main" : tab);
            if (car != null) garageCarId = car.id;
            var c = ShopTalk.CaseOf(S, car);
            paintPick = c != null && c.colorAsked ? c.paintPick : -1;
            paintView = "";
            mixCar = null;
            bool up = OverUp;
            if (!up) { if (PhoneLine.Now != null) PhoneLine.HangUp(); TalkDrop(); phonePlace = ""; }
            colorCall = shop.id; colorCallFrom = from;
            tab = "paint";
            if (up && ground == null) PhoneLine.HangUp();   // (from his garage or his yard: the house's menu opens there)
            Rebuild();
        }

        void ColorCallBack(bool picked)
        {
            string shop = colorCall;
            var car = GarageCar;
            int pick = !picked ? PhoneTalk.NoColor : paintPick >= 0 ? paintPick : Paint.SkinFor(car);
            colorCall = "";
            paintPick = -1; mixCar = null; paintView = "";
            tab = colorCallFrom == "" || colorCallFrom == "paint" ? "main" : colorCallFrom;
            colorCallFrom = "";
            Rebuild();
            string no = PhoneLine.Back(shop, PhoneTalk.AboutColor, (car != null ? car.id : "") + "|" + pick);
            if (no != null && picked) Toast(no.ToUpperInvariant());
        }

        /// <summary>The page's foot while they wait: one button, the price they work for. False: nobody is on the line.</summary>
        bool ColorCallFoot(OwnedCar car, int price, float top, float h)
        {
            if (colorCall == "") return false;
            CdAction("Btn_SPRAY", "THIS COLOR  ·  " + MenuKit.Money(price), "BACK TO THE CALL. THEY WRITE IT DOWN", ColL, top, ColW, h, MenuKit.Accent, () => ColorCallBack(true), null, 26);
            return true;
        }
    }

    /// <summary>A picture that is not taken yet: one car a frame, so a page with nine of them opens at once.</summary>
    public class CarPhotoWait : MonoBehaviour
    {
        public System.Action take;
        static int last = -1;
        void Update()
        {
            if (Time.frameCount == last) return;
            last = Time.frameCount;
            var t = take;
            take = null;
            t?.Invoke();
            Destroy(this);
        }
    }
}
