using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE NUMBER ON HIS PARKED CAR (life151; owner, 2026-12-30: "every time I drive my car it randomly has a new license plate
    /// number"). A shell that stands somewhere (<see cref="OnFoot.CarShell"/>: the garage, the shop's lot, a visit) wore no plate of
    /// ours at all, only what its texture has; now it has the number the save holds, where the drive's own plate sits
    /// (<see cref="PlateLamps.For(string,out Vector3,out Vector3,out Vector2,out Vector2)"/>), so the car he walks round is the car he
    /// drives. It rides on a bent tail and goes with a loose panel (<see cref="ISkinRiders"/>), and up with an open trunk.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParkedPlate : MonoBehaviour, ISkinRiders
    {
        MeshFilter body;
        MeshRenderer face, holder;
        OwnedCar car;
        Vector3 faceAt, holderAt;
        Quaternion turn = Quaternion.identity;
        bool onLid;
        string text = "";

        /// <summary>For the checks: what it reads ("" = none is drawn).</summary>
        public string Shown => face != null && face.enabled ? text : "";
        public Renderer Face => face;

        void ISkinRiders.OnTheSkin(List<Transform> into) => ((ISkinRiders)this).PlateOnTheSkin(into);
        void ISkinRiders.PlateOnTheSkin(List<Transform> into)
        {
            if (holder != null) into.Add(holder.transform);
            if (face != null) into.Add(face.transform);
        }
        Transform ISkinRiders.PlateFace => face != null ? face.transform : null;

        /// <summary>His number on this shell. Nothing on a model whose plate has not been measured.</summary>
        public static ParkedPlate Put(Transform shell, MeshFilter body, CarModelDef def, OwnedCar car)
        {
            if (shell == null || body == null || def == null || car == null) return null;
            if (!PlateLamps.For(def.key, out Vector3 p, out Vector3 n, out Vector2 size, out Vector2 frame)) return null;
            var me = shell.gameObject.AddComponent<ParkedPlate>();
            me.body = body;
            me.car = car;
            var inv = Quaternion.Inverse(Quaternion.Euler(0f, def.bodyYaw, 0f));
            var off = new Vector3(0f, def.bodyYOffset, def.bodyZOffset);
            me.turn = inv * Quaternion.LookRotation(-n, Vector3.up);
            me.faceAt = inv * (p + n * PlateLamps.FaceOff - off);
            me.holderAt = inv * (p + n * PlateLamps.HolderOff - off);
            bool has = frame.x > size.x + 0.01f || frame.y > size.y + 0.01f;
            if (has) me.holder = me.Quad("PlateHolder", PlateLamps.HolderMat, me.holderAt, new Vector2(Mathf.Max(frame.x, size.x + 0.02f), Mathf.Max(frame.y, size.y + 0.02f)));
            me.face = me.Quad("PlateFace", PlateLamps.FaceMat, me.faceAt, size);
            var parts = CarParts.PartsDef(def);
            if (parts != null && parts.openingParts != null)
                foreach (var op in parts.openingParts)
                {
                    if (op.mesh == null || CarParts.BitOf(op.name) != CarParts.Trunk) continue;
                    var lb = op.mesh.bounds;
                    lb.Expand(0.05f);
                    me.onLid = lb.Contains(me.faceAt);
                }
            me.LateUpdate();
            return me;
        }

        MeshRenderer Quad(string name, Material mat, Vector3 at, Vector2 size)
        {
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(body.transform, false);
            t.localPosition = at;
            t.localRotation = turn;
            // (the shell is stretched to the real car's width and length: a plate is a plate)
            var s = body.transform.localScale;
            bool side = Mathf.Abs((turn * Vector3.right).x) < 0.5f;
            t.localScale = new Vector3(size.x / Mathf.Max(0.01f, side ? s.z : s.x), size.y / Mathf.Max(0.01f, s.y), 1f);
            go.AddComponent<MeshFilter>().sharedMesh = PlateLamps.PlateMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        void LateUpdate()
        {
            if (face == null || car == null) return;
            bool on = PlateLamps.On;
            if (face.enabled != on) face.enabled = on;
            if (holder != null && holder.enabled != on) holder.enabled = on;
            if (!on) return;
            // (changed on the CHANGE PLATE page while the car stands here)
            string want = PlateLamps.PlateOf(car);
            if (want != text) { text = want; PlateLamps.Apply(face, text, false); }
            if (!onLid || face.transform.parent != body.transform) return;
            var parts = CarParts.Find(body);
            var lid = parts != null ? parts.PartTransform(CarParts.Trunk) : null;
            if (lid == null) return;
            Seat(face.transform, faceAt, lid);
            if (holder != null) Seat(holder.transform, holderAt, lid);
        }

        void Seat(Transform t, Vector3 at, Transform lid)
        {
            Quaternion rot = turn;
            CrashBody.BentOf(body, t, ref at, ref rot);
            t.SetPositionAndRotation(lid.TransformPoint(at), lid.rotation * rot);
        }
    }
}
