using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222 (owner 12-22, slide 8: "License Plate not displayed when viewing car in menu"). The car on the
    /// turntable and on the showroom stage wears the plate it wears on the road: the same face, the same seat on the
    /// shell (<see cref="PlateLamps.For(string,out Vector3,out Vector3,out Vector2,out Vector2)"/>), so MY CARS, the
    /// car's page, SPECS, SERVICE, PAINT, CHANGE PLATE, the adverts, the dealer's lot, NEW GAME's three lanes and the
    /// arcade's garage all show it.
    ///   * a car the player owns: its own text (<see cref="PlateLamps.PlateOf"/>);
    ///   * a car for sale: its owner's issued number, the same one every time that car is looked at;
    ///   * a car on a dealer's lot: the dealer's insert (a car in stock has no plate yet).
    /// Rear only, as on the road (the game's state issues no front plate). LAB row "platelamps" off = none.
    ///
    /// A BENT TAIL TAKES IT ALONG (carfix145; the owner, 12-26, his wrecked AE86 in the garage: "Car had serious damage and
    /// license plate is floating in space"), by the drive's own rule: plate and holder ride on the skin (CrashBody, <see
    /// cref="ISkinRiders"/>), and with the panel they are screwed to when it hangs or is gone (CarParts.TakePlates).
    /// </summary>
    public partial class CarViewer : ISkinRiders
    {
        void ISkinRiders.OnTheSkin(List<Transform> into) => ((ISkinRiders)this).PlateOnTheSkin(into);
        void ISkinRiders.PlateOnTheSkin(List<Transform> into)
        {
            if (!plateSeated) return;
            if (plateHolder != null) into.Add(plateHolder.transform);
            if (plateFace != null) into.Add(plateFace.transform);
        }
        Transform ISkinRiders.PlateFace => plateFace != null ? plateFace.transform : null;

        MeshRenderer plateFace, plateHolder;
        Vector3 plateAt, plateHolderAt;
        Quaternion plateRot = Quaternion.identity;
        string plateText = "";
        string plateDealer = "";
        bool plateOnLid, plateSeated;

        /// <summary>For the checks: what the plate on the shown car reads ("" = none is drawn).</summary>
        public string PlateShown => plateFace != null && plateFace.enabled ? (plateDealer.Length > 0 ? plateDealer : plateText) : "";
        public Renderer PlateRenderer => plateFace;

        /// <summary>The CHANGE PLATE page: the text as it is being typed, on the car.</summary>
        public void ShowPlate(string text)
        {
            plateDealer = "";
            plateText = text ?? "";
            FacePlate();
        }

        /// <summary>The shown car stands on a dealer's lot: the dealer's insert, not a plate.</summary>
        public void DealerPlate(string name)
        {
            plateDealer = name ?? "";
            FacePlate();
        }

        /// <summary>The text of the car on the turntable: the owner's, or the issued number of a car for sale.</summary>
        void PlateFor(OwnedCar car)
        {
            plateDealer = "";
            plateText = car != null ? PlateLamps.PlateOf(car)
                                    : PlateLamps.NumberFor(PlateLamps.StableHash("sale:" + (shownKey ?? "") + ":" + shownSkin));
            FacePlate();
        }

        void FacePlate()
        {
            if (plateFace == null) return;
            if (plateDealer.Length > 0) PlateLamps.ApplyInsert(plateFace, plateDealer);
            else PlateLamps.Apply(plateFace, plateText, false);
        }

        /// <summary>A new shell is on the turntable: the plate where that shell's plate goes (CarLights.PlacePlate's
        /// seat, in the same body frame, so the turntable and the road show the same thing).</summary>
        void SeatPlate(CarModelDef def)
        {
            plateSeated = false;
            if (def == null || bodyRoot == null) return;
            if (plateHolder == null) plateHolder = PlateQuad("PlateHolder", PlateLamps.HolderMat);
            if (plateFace == null) plateFace = PlateQuad("PlateFace", PlateLamps.FaceMat);
            var mb = def.bodyMesh != null ? def.bodyMesh.bounds : new Bounds(Vector3.zero, new Vector3(1.7f, 1.2f, 4.1f));
            var yaw = Quaternion.Euler(0f, def.bodyYaw, 0f);
            var off = new Vector3(0f, def.bodyYOffset, def.bodyZOffset);
            if (!PlateLamps.For(def.key, out Vector3 p, out Vector3 n, out Vector2 size, out Vector2 holder))
            {
                // not measured: the middle of the tail, a hand under the tail lamps (as CarLights)
                float tail = float.MaxValue;
                for (int c = 0; c < 8; c++)
                    tail = Mathf.Min(tail, (yaw * new Vector3((c & 1) == 0 ? mb.min.x : mb.max.x, 0f, (c & 4) == 0 ? mb.min.z : mb.max.z) + off).z);
                float y = def.LampsMeasured ? def.tailLamp.y - 0.08f : mb.min.y + off.y + mb.size.y * 0.40f;
                p = new Vector3(0f, y, tail); n = Vector3.back; size = PlateLamps.PlateSize; holder = Vector2.zero;
            }
            var inv = Quaternion.Inverse(yaw);
            plateRot = inv * Quaternion.LookRotation(-n, Vector3.up);
            plateAt = inv * (p + n * PlateLamps.FaceOff - off);
            plateHolderAt = inv * (p + n * PlateLamps.HolderOff - off);
            plateFace.transform.localScale = new Vector3(size.x, size.y, 1f);
            bool has = holder.x > size.x + 0.01f || holder.y > size.y + 0.01f;
            plateHolder.transform.localScale = has
                ? new Vector3(Mathf.Max(holder.x, size.x + 0.02f), Mathf.Max(holder.y, size.y + 0.02f), 1f) : Vector3.zero;
            // on the boot lid or on the bumper: a plate on the lid goes up with it (OPEN TRUNK)
            plateOnLid = false;
            var parts = CarParts.PartsDef(def);
            if (parts != null && parts.openingParts != null)
                foreach (var op in parts.openingParts)
                {
                    if (op.mesh == null || CarParts.BitOf(op.name) != CarParts.Trunk) continue;
                    var lb = op.mesh.bounds;
                    lb.Expand(0.05f);
                    plateOnLid = lb.Contains(plateAt);
                }
            plateSeated = true;
            Seat(plateHolder.transform, plateHolderAt, null); Seat(plateFace.transform, plateAt, null);
            CrashBody.LampsPlaced(this);      // (this shell's seat, not the last car's, is where a dent takes them from)
            PosePlate();
        }

        /// <summary>On the skin as it was made, or (<paramref name="body"/>: the body) as it is bent now, and up with an open lid.</summary>
        void Seat(Transform t, Vector3 at, MeshFilter body, Transform lid = null)
        {
            Quaternion rot = plateRot;
            if (body != null) CrashBody.BentOf(body, t, ref at, ref rot);
            if (lid != null) t.SetPositionAndRotation(lid.TransformPoint(at), lid.rotation * rot);
            else { t.localPosition = at; t.localRotation = rot; }
        }

        MeshRenderer PlateQuad(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(bodyRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = PlateLamps.PlateMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        /// <summary>Before every picture: shown or not (the LAB row, live), and up with an open boot lid.</summary>
        void PosePlate()
        {
            if (plateFace == null) return;
            bool on = PlateLamps.On && plateSeated && Shown != null;
            if (plateFace.enabled != on) plateFace.enabled = on;
            bool hold = on && plateHolder.transform.localScale.x > 0.01f;
            if (plateHolder.enabled != hold) plateHolder.enabled = hold;
            if (!on) return;
            if (plateFace.transform.parent != bodyRoot) return;      // (it hangs on a lid or a bumper that came loose, and goes where that goes)
            Transform lid = null;
            if (plateOnLid)
            {
                var parts = CarParts.Find(bodyFilter);
                if (parts != null) lid = parts.PartTransform(CarParts.Trunk);
            }
            // (the lid's own frame is the body's while it is shut: CarParts.Solve)
            Seat(plateFace.transform, plateAt, bodyFilter, lid);
            Seat(plateHolder.transform, plateHolderAt, bodyFilter, lid);
        }

        // ---- CHANGE PLATE: the stage with the car's tail to the camera ----
        bool plateClose;
        const float TailYaw = 16f;   // (zero is square-on from behind)

        /// <summary>The CHANGE PLATE page: the showroom stage in <paramref name="panel"/>, the car's tail near the
        /// camera and at rest, so the plate being typed is what is seen. A drag still turns it a little.</summary>
        public void AttachTail(RectTransform panel)
        {
            AttachStudio(panel);
            plateClose = true;
            yaw = TailYaw;
            RenderNow();
        }

        /// <summary>Back to the turning car (every page that shows a car but CHANGE PLATE).</summary>
        void EndFaceTail()
        {
            if (!plateClose) return;
            plateClose = false;
            yaw = 215f;
        }

        bool TickTail()
        {
            if (!plateClose) return false;
            yaw = Mathf.Clamp(yaw + dragYaw, -70f, 70f);
            dragYaw = 0f;
            turnVel = 0f;
            if (rig != null) rig.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return true;
        }

        /// <summary>The whole tail across the panel, the plate a little under its middle.</summary>
        void PlaceTailCamera(float aspect)
        {
            float vf = StudioFov * Mathf.Deg2Rad * 0.5f, hf = Mathf.Atan(Mathf.Tan(vf) * aspect);
            float a = TailYaw * Mathf.Deg2Rad;
            float across = 0.5f * (carWidth * Mathf.Cos(a) + 0.55f * carLength * Mathf.Sin(a)) * 1.06f;
            float up = carHeight * 0.5f * 1.16f;
            float d = Mathf.Max(across / Mathf.Tan(hf), up / Mathf.Tan(vf)) + carLength * 0.5f;
            var focus = rig.position + Vector3.up * (carHeight * 0.48f);
            cam.transform.position = focus + Quaternion.Euler(5f, 0f, 0f) * new Vector3(0f, 0f, -d);
            cam.transform.rotation = Quaternion.LookRotation(focus - cam.transform.position, Vector3.up);
            cam.farClipPlane = Mathf.Max(60f, d * 4f);
            if (floorPool != null) floorPool.transform.localScale = new Vector3(carLength, 1f, carLength);
        }
    }
}
