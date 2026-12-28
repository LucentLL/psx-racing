using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace PSXRacing.EditorTools
{
    /// <summary>Reads wheel and hub as the picture has them: first thing in PostLateUpdate, when every LateUpdate has run (the wheels move in the
    /// physics step, the body in LateUpdate, the kit in LateUpdate at 900). Hung in the frame itself: a script of the Editor folder cannot be put on
    /// an object from a file of its own, and in another's file Unity ignores its execution order.</summary>
    sealed class GearDrawn
    {
        public InspectionGear gear; public System.Func<int, float> ride;
        public Transform[] hubs, wheels;
        public float most = -1f, least = 1f, off; public int frames, past, under;
        PlayerLoopSystem before;

        public GearDrawn(InspectionGear g, System.Func<int, float> r)
        {
            gear = g; ride = r;
            before = PlayerLoop.GetCurrentPlayerLoop();
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(PostLateUpdate)) continue;
                var list = new System.Collections.Generic.List<PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                list.Insert(0, new PlayerLoopSystem { type = typeof(GearDrawn), updateDelegate = Read });
                loop.subSystemList[i].subSystemList = list.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        public void End() => PlayerLoop.SetPlayerLoop(before);

        void Read()
        {
            if (gear == null || !gear.Inspecting) return;
            if (hubs == null || hubs[0] == null)
            {
                var all = gear.GetComponentInChildren<InspectionKit>().GetComponentsInChildren<Transform>(true);
                hubs = new Transform[4];
                for (int i = 0; i < 4; i++) hubs[i] = System.Array.Find(all, x => x.name == "RG_Hub_" + new[] { "FL", "FR", "RL", "RR" }[i]);
            }
            frames++; bool over = false;
            for (int i = 0; i < 4; i++)
            {
                float h = ride(i);
                most = Mathf.Max(most, h); over |= h > gear.Motion.Rise + 0.0005f;
                least = Mathf.Min(least, h); if (h < -gear.Motion.Drop - 0.0005f) under++;
                off = Mathf.Max(off, Vector3.Distance(hubs[i].position, wheels[i].position));   // (the two pictures themselves)
            }
            if (over) past++;
        }
    }
}
