using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE SHOWROOM STAGE IN A REAL ROOM (envpacks-1224). The stage's picture (CarViewer.Studio.cs) with one of the three rooms round the
    /// car in place of the black: <see cref="EnvRoom"/> brings the room, its light for the hour and the panorama for the paint; here the
    /// camera is put in it, the floor's mirror is drawn, and the car takes the light of the spot it stands on. The car turns on its spot
    /// as it did; the room stands still.
    ///
    /// The screen says which room a page stands in (<see cref="RoomFor"/>); a page with none, a build without the rooms and the LAB row
    /// CARS IN ROOMS at OLD all give the black stage as before.
    /// </summary>
    public partial class CarViewer
    {
        /// <summary>Which room this page's stage stands in ("Showroom", "Service", "Garage"; null = the black stage). Asked at every
        /// AttachStudio (LifeHomeScreen.Rooms.cs).</summary>
        public System.Func<string> RoomFor;

        EnvRoom room;
        string roomName;
        int roomHour = -1;
        float roomCover = -1f;
        Camera mirrorCam;
        RenderTexture mirrorRt, mirrorSs;

        public EnvRoom Room => room;

        /// <summary>Whose shop that room is where it is not the one it was built for (a place's id, or null): EnvRoom.Sign.</summary>
        public System.Func<string> ShopFor;

        void TakeRoom() { TakeTheRoom(); if (room != null && roomName == "Service") room.Sign(ShopFor?.Invoke()); if (room != null && roomName == "Home") DressGarage(); }

        void TakeTheRoom()
        {
            string want = EnvRoom.On && RoomFor != null ? RoomFor() : null;
            if (want == roomName && (room != null || string.IsNullOrEmpty(want))) return;
            if (string.IsNullOrEmpty(want) && tone != null) { tone.Leave(); tone = null; }
            DropRoom();
            roomName = want;
            if (string.IsNullOrEmpty(want)) return;
            room = EnvRoom.Load(want, rig.parent);
            roomHour = -1;
            if (room == null)
            {
                // a room this build does not have (PC141 brings only the showroom): the black stage, and the last room's sound goes with it
                roomName = null;
                if (tone != null) { tone.Leave(); tone = null; }
                return;
            }
            if (tone != null && tone.room != want) { tone.Leave(); tone = null; }
            if (tone != null) tone.Stay(); else tone = RoomTone.On(transform, want);
        }

        RoomTone tone;

        /// <summary>No stage any more: the room goes. Every page is built anew at a press of a button, so LeaveStudio alone only says "perhaps".</summary>
        void LeaveRoom()
        {
            if (studio) return;
            if (room != null) DropRoom();
            if (tone != null) { tone.Leave(); tone = null; }
        }

        void DropRoom()
        {
            if (room != null) { if (Application.isPlaying) Destroy(room.gameObject); else DestroyImmediate(room.gameObject); }
            room = null; roomName = null;
            foreach (var t in new[] { mirrorRt, mirrorSs })
                if (t != null) { t.Release(); if (Application.isPlaying) Destroy(t); else DestroyImmediate(t); }
            mirrorRt = mirrorSs = null;
        }

        /// <summary>(preview tools) this hour instead of the career's: TimeOfDay index, or -1.</summary>
        public static int PreviewHour = -1;
        public static float PreviewCover = -1f;
        public static int PreviewSeason = (int)Season.Winter;

        static int hourAt = -1;
        static EnvRoom.Hour hourNow;

        static EnvRoom.Hour RoomHour()
        {
            var h = new EnvRoom.Hour { index = TimeOfDay.Noon, season = (int)Season.Fall };
            var s = LifeSimManager.State;
            if (s != null && PreviewHour < 0)
            {
                // (asked every frame: worked out when the clock moves)
                int at = s.day * 16 + s.slotIndex;
                if (at == hourAt) return hourNow;
                h.index = TimeOfDay.ForSlot(s.slotIndex, s.day);
                h.season = (int)Seasons.Of(s.day);
                var w = Seasons.At(s.day, h.index, "Charlotte");
                h.cover = w.precip != PrecipKind.None ? 1f : w.sky == SkyKind.Clear ? 0f : w.sky == SkyKind.Overcast ? 0.9f : 0.35f;
                h.precip = w.precip != PrecipKind.None ? Mathf.Max(0.3f, w.precipRate) : 0f;
                h.snow = w.snowDepthCm > 0.5f;
                hourAt = at; hourNow = h;
            }
            if (PreviewHour >= 0) { h.index = PreviewHour; h.cover = Mathf.Max(0f, PreviewCover); h.precip = 0f; h.snow = false; h.season = PreviewSeason; }
            return h;
        }

        /// <summary>The camera in the room: the car as big as the stage lets it, but never back through the wall behind.</summary>
        void PlaceRoomCamera(float aspect)
        {
            float vf = room.fov * Mathf.Deg2Rad * 0.5f, hf = Mathf.Atan(Mathf.Tan(vf) * aspect);
            float pitch = room.camPitch * Mathf.Deg2Rad;
            float halfW = 0.5f * Mathf.Sqrt(carLength * carLength + carWidth * carWidth);
            float halfH = 0.5f * (carHeight * Mathf.Cos(pitch) + 2f * halfW * Mathf.Sin(pitch));
            // a little farther off than the black stage's frame: the room is part of the picture
            float d = Mathf.Max(halfW / Mathf.Sin(hf), halfH / Mathf.Tan(vf) + halfW * 0.5f) * 1.33f;
            if (d > room.camBack)
            {
                // a narrow stage: wider lens from the same place
                float k = d / room.camBack;
                vf = Mathf.Min(Mathf.Atan(Mathf.Tan(vf) * k), 35f * Mathf.Deg2Rad);
                d = room.camBack;
            }
            cam.fieldOfView = vf * 2f * Mathf.Rad2Deg / Mathf.Max(1f, PreviewZoom);
            var turn = Quaternion.Euler(room.camPitch, room.camYaw, 0f);
            var focus = rig.position + Vector3.up * (carHeight * 0.5f);
            cam.transform.position = focus + turn * new Vector3(0f, 0f, -d);
            // the car a little under the middle: more room over it than floor under it
            cam.transform.rotation = Quaternion.Euler(room.camPitch - Mathf.Atan(Mathf.Tan(vf) * room.lookUp) * Mathf.Rad2Deg, room.camYaw, 0f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
        }

        /// <summary>The plate's camera in the room: the stage's own frame, but looking the way the room is meant to be looked at (the car is turned with
        /// that) and from no farther off than its camera goes; what is lost in distance the lens makes up. (On the stage's own line it stood outside
        /// the garage door, with a far end of 60 m that cut off all that is drawn out there: a black band.)</summary>
        void TailInRoom(float aspect)
        {
            PlaceTailCamera(aspect);
            var focus = rig.position + Vector3.up * (carHeight * 0.48f);
            float d = Vector3.Distance(cam.transform.position, focus), tail = carLength * 0.5f, t = Mathf.Tan(StudioFov * Mathf.Deg2Rad * 0.5f);
            if (d > room.camBack) { t *= (d - tail) / Mathf.Max(0.5f, room.camBack - tail); d = room.camBack; }
            var turn = Quaternion.Euler(5f, room.camYaw, 0f);
            cam.transform.position = focus + turn * new Vector3(0f, 0f, -d);
            cam.transform.rotation = turn;
            cam.fieldOfView = Mathf.Min(2f * Mathf.Atan(t) * Mathf.Rad2Deg, 60f) / Mathf.Max(1f, PreviewZoom);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
        }

        /// <summary>The whole studio frame with a room round the car. False: no room, the black stage draws it.</summary>
        bool RenderRoom(float aspect)
        {
            if (room == null) return false;
            var h = RoomHour();
            int key = h.season * 1000 + h.index * 100 + Mathf.RoundToInt(h.precip * 9f) * 2 + (h.snow ? 1 : 0);
            if (key != roomHour || h.cover != roomCover) { room.SetHour(h); roomHour = key; roomCover = h.cover; }
            if (floorPool != null) floorPool.enabled = false;
            if (backGlow != null) backGlow.enabled = false;
            // the floor shades itself under the car (PSX/Room, CarOver); the stage's round blobs would lie over it
            var blob = shadow != null ? shadow.GetComponent<Renderer>() : null;
            if (blob != null) blob.enabled = false;
            if (softShadow != null) softShadow.enabled = false;
            float turned = garage ? 180f : yaw + room.camYaw;   // (garage153: backed in)
            rig.localRotation = Quaternion.Euler(0f, turned, 0f);
            if (garage) PoseGarage(aspect); else if (plateClose) TailInRoom(aspect); else PlaceRoomCamera(aspect);
            HangCar(garage);   // (CarViewer.Raised.cs; put back at the frame's end)
            float up = garage ? raisedBy : 0f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            if (globals != null) globals.Apply();
            var envTex = Shader.GetGlobalTexture(EnvPanoId);
            float envOn = Shader.GetGlobalFloat(EnvOnId), envBias = Shader.GetGlobalFloat(EnvLodBiasId);
            var envEye = Shader.GetGlobalVector(EnvEyeId);

            var size = garage && carGone ? new Vector3(0.01f, 0.01f, 0.01f) : new Vector3(carWidth, carHeight, carLength);
            room.Push(turned, size, garage && carGone || up > 0f ? Vector4.zero : WheelsOnFloor(), up);
            float inSun = room.CarInSun(turned, size, up);
            // the car's own light: the spot's baked light, and the sun over it as far as it stands in it
            // (the lamps and windows are in what the paint mirrors: the one light that stands for them all laid a second, wide spark over
            // them, a pale blotch in the windscreen. Most of it comes from all round instead, as from rows of tubes; the sun keeps its own)
            const float Round = 0.6f;
            var key1 = room.CarKey * (1f - Round); var dir = room.CarDir;
            var round = room.CarKey * (Round * 0.45f);
            if (inSun > 0f)
            {
                var sc = room.SunColor * inSun;
                float a = key1.grayscale, b = sc.grayscale;
                dir = (dir * a + room.SunDir * b).normalized;
                key1 += sc;
            }
            Shader.SetGlobalVector(LightDirId, new Vector4(dir.x, dir.y, dir.z, 0f));
            Shader.SetGlobalVector(LightColorId, key1);
            Shader.SetGlobalVector(AmbientId, room.CarSide + round);
            Shader.SetGlobalVector(SkyAmbientId, room.CarUp + round * 1.6f);
            // (a tire is as black as its own shadow: the light a pale floor throws back at it is what tells the two apart)
            foreach (var r in wheelRenderers) if (r != null)
            {
                floorLight ??= new MaterialPropertyBlock(); r.GetPropertyBlock(floorLight);
                floorLight.SetVector(AmbientId, (room.CarSide + round) * WheelFloorLight); floorLight.SetVector(SkyAmbientId, (room.CarUp + round * 1.6f) * Mathf.Sqrt(WheelFloorLight));
                r.SetPropertyBlock(floorLight);
            }
            Shader.SetGlobalColor(FogColorId, Color.black);
            Shader.SetGlobalVector(PaintWorldId, new Vector4(1f, 0f, 0f, 0f));
            var pano = room.MixPano();
            Shader.SetGlobalTexture(EnvPanoId, pano != null ? pano : StudioPano);
            Shader.SetGlobalFloat(EnvOnId, 1f);
            Shader.SetGlobalFloat(EnvLodBiasId, Mathf.Log((pano != null ? pano.width : 512) / 512f, 2f));
            Shader.SetGlobalVector(EnvEyeId, Vector4.zero);

            ApplyWater();
            DrawMirror();
            Send(cam, studioSs);
            Graphics.Blit(studioSs, studioRt);

            HangCar(false);
            foreach (var r in wheelRenderers) CarPaint.DullWheels(r);
            EnvRoom.MirrorOn(null);
            if (blob != null) blob.enabled = true;
            Shader.SetGlobalTexture(EnvPanoId, envTex);
            Shader.SetGlobalFloat(EnvOnId, envOn);
            Shader.SetGlobalFloat(EnvLodBiasId, envBias);
            Shader.SetGlobalVector(EnvEyeId, envEye);
            if (globals != null) globals.Apply();
            if (studioImage != null && studioImage.texture != studioRt) studioImage.texture = studioRt;
            return true;
        }

        const float WheelFloorLight = 2.2f;
        MaterialPropertyBlock floorLight;

        /// <summary>Where the tires touch the floor, in the car's own frame (EnvRoom.Push).</summary>
        Vector4 WheelsOnFloor()
        {
            float track = 0f, wide = 0f, front = float.MinValue, rear = float.MaxValue; int n = 0;
            for (int i = 0; i < 4; i++)
            {
                var f = wheelFilters[i]; if (f == null || f.sharedMesh == null || wheelRenderers[i] == null || !wheelRenderers[i].enabled) continue;
                var b = f.sharedMesh.bounds; var t = f.transform; var at = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, b.center);
                track += Mathf.Abs(at.x); wide += Mathf.Abs(t.localScale.x) * b.extents.x; front = Mathf.Max(front, at.z); rear = Mathf.Min(rear, at.z); n++;
            }
            return n == 4 ? new Vector4(track / n, front, rear, wide / n) : Vector4.zero;
        }

        static void Send(Camera c, RenderTexture to)
        {
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = to };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(c, req)) { UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(c, req); return; }
            var keep = c.targetTexture;
            c.targetTexture = to; c.Render(); c.targetTexture = keep;
        }

        /// <summary>The polished floor: the room and the car once more from as far under the floor as the camera is over it, the floors
        /// left out. Seen from there left and right are swapped, which PSX/Room swaps back. A phone does without.</summary>
        void DrawMirror()
        {
            if (!(PlatformProfile.PC || Application.isEditor) || room.floors == null || room.floors.Length == 0) { EnvRoom.MirrorOn(null); return; }
            int w = Mathf.Max(64, studioRt.width), h = Mathf.Max(32, studioRt.height);
            if (mirrorSs == null || mirrorSs.width != w || mirrorSs.height != h)
            {
                foreach (var t in new[] { mirrorRt, mirrorSs }) if (t != null) { t.Release(); if (Application.isPlaying) Destroy(t); else DestroyImmediate(t); }
                mirrorSs = new RenderTexture(w, h, 24, RenderTextureFormat.Default) { name = "RoomMirrorDraw", filterMode = FilterMode.Bilinear, antiAliasing = 1 };
                mirrorSs.Create();
                mirrorRt = new RenderTexture(w, h, 0, RenderTextureFormat.Default) { name = "RoomMirror", filterMode = FilterMode.Trilinear, antiAliasing = 1, useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Clamp };
                mirrorRt.Create();
            }
            if (mirrorCam == null)
            {
                var go = new GameObject("MirrorCamera");
                go.transform.SetParent(rig.parent, false);
                mirrorCam = go.AddComponent<Camera>();
                mirrorCam.enabled = false;
            }
            mirrorCam.CopyFrom(cam);
            mirrorCam.enabled = false;
            mirrorCam.targetTexture = null;
            mirrorCam.aspect = cam.aspect;
            float fy = room.transform.position.y;
            Vector3 M(Vector3 v) => new Vector3(v.x, -v.y, v.z);
            var p = cam.transform.position;
            mirrorCam.transform.position = new Vector3(p.x, 2f * fy - p.y, p.z);
            mirrorCam.transform.rotation = Quaternion.LookRotation(M(cam.transform.forward), M(cam.transform.up));
            foreach (var f in room.floors) if (f != null) f.enabled = false;
            EnvRoom.MirrorOn(null);
            Send(mirrorCam, mirrorSs);
            foreach (var f in room.floors) if (f != null) f.enabled = true;
            Graphics.Blit(mirrorSs, mirrorRt);
            EnvRoom.MirrorOn(mirrorRt);
        }
    }
}
