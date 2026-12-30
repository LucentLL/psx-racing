using System.Collections;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>THE ENGINE ON THE HOIST, ON FOOT IN THE GARAGE (12-29), played: home on foot twice (the second time nothing is compiled
    /// any more), a car whose engine has a model: when it hangs against when the room is filled, the steps it took, the photograph
    /// never beside it; the two LAB rows flipped live; then a car without a model. LifePc148.PlayHoist</summary>
    public partial class DeskPlayRunner
    {
        IEnumerator HoistHome(CarSpec spec, string key, string how)
        {
            S.ActiveCar.specId = spec.id; S.ActiveCar.fuel = 60f;
            HomeWalk.Enter();
            GarageWorld world = null; HoistLook hoist = null;
            float t0 = Time.realtimeSinceStartup, filled = -1f, hung = -1f; int filledAt = 0, hungAt = 0; bool both = false, late = false;
            var built = typeof(GarageWorld).GetField("built", Inst);
            while (Time.realtimeSinceStartup - t0 < 60f && (filled < 0f || hoist == null || hoist.HungKey != key || Time.realtimeSinceStartup - filled < 1.5f))
            {
                yield return null;
                if (world == null) { world = FindFirstObjectByType<GarageWorld>(); if (world == null) continue; }
                if (filled < 0f && (bool)built.GetValue(world)) { filled = Time.realtimeSinceStartup; filledAt = Time.frameCount; }
                if (hoist == null) hoist = FindFirstObjectByType<HoistLook>();
                var pic = GameObject.Find("EngineSprite");
                if (key != null && pic != null && HoistLook.Asked >= 0f && filled >= 0f) late = true;
                if (hoist == null) continue;
                if (hoist.Hung != null && pic != null) both = true;
                if (hung < 0f && hoist.HungKey != null) { hung = Time.realtimeSinceStartup; hungAt = Time.frameCount; }
                if (key == null && filled > 0f && Time.realtimeSinceStartup - filled > 1.5f) break;
            }
            Ok(world != null && filled > 0f && hoist != null, how + ": the garage is there");
            if (hoist == null) yield break;
            Ok(hoist.HungKey == key, how + ": on the hoist", (hoist.HungKey ?? "the picture") + " for " + spec.id);
            if (key != null)
            {
                Ok(hungAt <= filledAt, how + ": it hangs in the frame the room is filled", (hungAt - filledAt) + " frames after it; room filled " + (filled - HoistLook.Asked).ToString("0.00") + " s after the place opened, engine " + (hung - HoistLook.Asked).ToString("0.00") + " s");
                Ok(!both && !late, how + ": the photograph is never seen beside it or before it");
                Ok(HoistLook.HangMs < 8f, how + ": no step over 8 ms", HoistLook.HangSteps + " ms");
            }
            else Ok(GameObject.Find("EngineSprite") != null, how + ": the photograph hangs");
        }

        IEnumerator HoistPlay()
        {
            DontDestroyOnLoad(gameObject);
            if (DeskShots.Blind) foreach (LogType t in System.Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            var spec = LifePc148.CarWith(EngineReal.I4FR, "fastback_96"); var other = LifePc148.CarWith(EngineReal.I4FF, "civic_eg"); var none = LifePc148.CarWith(null);
            yield return HoistHome(spec, EngineReal.I4FR, "first");
            yield return HoistHome(other, EngineReal.I4FF, "a second time, a Civic");
            yield return HoistHome(spec, EngineReal.I4FR, "a third time");
            var hoist = FindFirstObjectByType<HoistLook>();
            bool was = EngineReal.On;
            EngineReal.On = false; yield return Frames(4);
            Ok(hoist.Hung == null && GameObject.Find("EngineSprite") != null, "LAB realengines off: the photograph, live");
            EngineReal.On = true; yield return Frames(30);
            Ok(hoist.HungKey == EngineReal.I4FR && GameObject.Find("EngineSprite") == null, "on again: the engine");
            EngineReal.On = was;
            HoistLook.On = false; yield return Frames(4);
            Ok(hoist.Hung == null && GameObject.Find("EngineSprite") != null && GameObject.Find("HoistCrane") == null, "LAB hoistlook off: the old crane with its photograph");
            HoistLook.On = true; yield return Frames(30);
            Ok(hoist.HungKey == EngineReal.I4FR, "on again: the engine");
            Ok(CarEngineBay.EngineAssets.Users(EngineReal.I4FR) >= 1, "the asset is held", CarEngineBay.EngineAssets.Users(EngineReal.I4FR));
            yield return HoistHome(none, null, "a car without a model");
            Ok(CarEngineBay.EngineAssets.Users(EngineReal.I4FF) == 0 && CarEngineBay.EngineAssets.Users(EngineReal.I4FR) == 0, "the engines are let go");
        }
    }
}
