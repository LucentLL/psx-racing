using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TAIL AND ITS LAMPS AFTER A HARD HIT (12-29): from 3 m, day, night with the running lights, night on the brakes. PSX_CB_LAMPS=1 with
    /// PSX_CB_CARS. Nothing in here but what an older revision has too: the same file goes into PC148's code for the picture beside it.
    ///   mint     nobody hit it (the red of its own lamps on its own paint)
    ///   rub      rubbed along the tail, the body not bent (the strongest scuffs there are)
    ///   corner   another car into the right rear corner at 45 mph
    ///   full     another car square into the tail at 45 mph
    ///   own      the dents of his saved car (PSX_CB_ROW), if it has any
    /// </summary>
    public static partial class CrashBench
    {
        /// <summary>A picture that is on the disk is not made again (PSX_CB_RESUME=1): the owner's game ends every run of ours, any time.</summary>
        static bool Resume => Env("PSX_CB_RESUME", "0") == "1";
        static bool There(string file) => Resume && File.Exists(file) && new FileInfo(file).Length > 20000;
        /// <summary>Whole or not at all: a run that is ended in the middle leaves no half picture.</summary>
        static void Keep(string file, Texture2D tex)
        {
            File.WriteAllBytes(file + ".part", tex.EncodeToPNG());
            if (File.Exists(file)) File.Delete(file);
            File.Move(file + ".part", file);
        }

        /// <summary>What this sandbox has no shader for (whole houses in pink) stands in no picture.</summary>
        static void NoPink()
        {
            int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterials.Any(m => m == null || m.shader == null || !m.shader.isSupported || m.shader.name.Contains("InternalError"))) { r.enabled = false; n++; }
            L($"  left out, no shader for them here: {n} renderers");
        }

        static void Lamps(string key, string outDir, Camera cam, Transform t, CarBody body, BoxCollider box, CarModelDef def, CarLights lights, LifeState st, OwnedCar owned, DamageModel.Shell sh, Light sun, PSXGlobals globals, System.Action dress)
        {
            float back = -sh.half.z, low = -0.15f * sh.half.y, y0 = box.center.y;
            var hits = new List<(string id, System.Action make)>
            {
                ("mint", () => { }),
                ("rub", () => StrikeCase(st, owned, sh, Cases(sh).First(c => c.id == "light"))),
                ("corner", () => StrikeCase(st, owned, sh, Cases(sh).First(c => c.id == "k45"))),
                ("full", () => StrikeCase(st, owned, sh, new Case { id = "t45", word = "tail, full width, 45 mph", p = new Vector3(0f, low, back), d = Vector3.forward, a = 0.95f, b = 0.46f, dv = 20.1f })),
                ("own", () => { }),
            };
            var eyes = new[] { ("behind", new Vector3(-0.25f, y0 + 0.85f, back - 3f), new Vector3(-0.1f, y0 + 0.02f, back)), ("corner", new Vector3(sh.half.x + 1.15f, y0 + 0.75f, back - 2.7f), new Vector3(0.45f * sh.half.x, y0, back + 0.15f)) };
            foreach (var (id, make) in hits)
            {
                var own = id == "own" ? RowDents(key) : null; if (own != null && own.Count == 0) { L("  no dents of his own on this car"); continue; }
                string File0(int hour, string eye) => Path.Combine(outDir, $"{key}_{id}_{(hour == 0 ? "day" : hour == 1 ? "night" : "brake")}_{eye}.png");
                if (Enumerable.Range(0, 3).All(h => eyes.All(e => There(File0(h, e.Item1))))) continue;
                Wipe(owned); make(); dress();
                if (own != null) CrashBody.Apply(body.bodyFilter, CrashShape.ToBox(t, box.center, body.bodyRenderer.transform.localToWorldMatrix), own, true, true, def);
                lights.SetLampOut(DamageView.LookOf(owned).lampOut); DamageCabin.Step(true);
                for (int hour = 0; hour < 3; hour++)
                {
                    TimeOfDay.Apply(hour > 0 ? TimeOfDay.Night : TimeOfDay.Noon, sun); if (globals != null) globals.Apply();
                    lights.PreviewBuild(hour > 0, hour == 2);
                    if (id == "rub")      // (as DamageLook writes a rubbed tail, but no dent under it: the body stays as it was made)
                    {
                        CrashBody.Apply(body.bodyFilter, CrashShape.ToBox(t, box.center, body.bodyRenderer.transform.localToWorldMatrix), new List<Dent>(), true, true, def);
                        var b = new MaterialPropertyBlock(); body.bodyRenderer.GetPropertyBlock(b);
                        b.SetFloat("_PSXDmgOn", 1f); b.SetFloat("_PSXDentOn", 0f); b.SetVector("_PSXDmgA", new Vector4(0f, 1f, 0f, 0f)); b.SetVector("_PSXDmgB", new Vector4(0f, 0f, -0.7f, 1.0686f)); body.bodyRenderer.SetPropertyBlock(b);
                    }
                    foreach (var (eye, from, to) in eyes)
                    {
                        string f = File0(hour, eye); if (There(f)) continue;
                        cam.fieldOfView = 40f; Vector3 e = t.TransformPoint(from);
                        cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(t.TransformPoint(to) - e, Vector3.up)); PCLook.Trees(cam);
                        var tex = PCLook.Shot(cam, 2572, 1447); Keep(f, tex); Object.DestroyImmediate(tex);
                    }
                }
                L($"  LAMPS {key} {id}: lamps out {DamageView.LookOf(owned).lampOut}, bent {body.bodyFilter.sharedMesh != def.BodyMeshFor(false)}");
            }
            lights.SetLampOut(0); lights.PreviewBuild(false); TimeOfDay.Apply(TimeOfDay.Noon, sun); if (globals != null) globals.Apply(); Wipe(owned); dress();
        }
    }
}
