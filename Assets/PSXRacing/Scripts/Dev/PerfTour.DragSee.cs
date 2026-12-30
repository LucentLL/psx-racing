using System.Collections;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>see</c> (12-30; pictures: needs the card): what he sees at every step of a start, from behind the car with the words of the keyboard, over the
    /// hood with the pad's, from the seat with the touch screen's; and once the other car jumping the start. With every line of words how wide it is, and
    /// whether it, the small tree and anything else of the HUD lie over each other, here and in a 4:3 picture.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator DragSee(CityWorld world, OffscreenView off)
        {
            var run = DragRun.Active; if (run == null || run.tree == null || off == null) { DragSay("SEE no tree or no card"); yield break; }
            yield return DragStand(world, 150f, -158f, 150f, 1f); DebugWorldOps.SetHour(2); car.manualMode = false; var was = ChaseCamera.Current; { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            float gas = 0f, brk = 1f, wheel = 0f; run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; Time.captureDeltaTime = 1f / 60f;   // (a picture takes a third of a second to save: the game must not notice)
            var hud = FindAnyObjectByType<RaceHUD>(); int bad = 0; float widest = 0f; string widestSaid = "";
            string only = System.Environment.GetEnvironmentVariable("PSX_SEE");   // PSX_SEE=cockpit: this one alone
            foreach (var (name, view, hands, early) in new[] { ("chase", ChaseCamera.View.Chase, 0, false), ("hood", ChaseCamera.View.Hood, 1, false), ("cockpit", ChaseCamera.View.Cockpit, 2, false), ("bumper", ChaseCamera.View.Bumper, 0, false), ("red", ChaseCamera.View.Chase, 0, true) })
            {
                if (!string.IsNullOrEmpty(only) && !only.Contains(name)) continue;
                ChaseCamera.PreviewView(view); DragRun.ToolHands = hands; run.rival.ToolReaction = early ? -0.10f : float.NaN; gas = 0f; brk = 1f; run.ToolRun(1); yield return null; while (run.Cutting) yield return null; DragHud(off);
                int lane = run.lane, shot = 0; float t0 = Time.time, line = float.NaN, ready = float.NaN; string prompt = null; bool Take(int n, bool when, string what) { if (shot != n || !when) return false; shot++; DragShot(off, $"see_{name}_{n + 1}_{what}"); return true; }
                while (Time.time - t0 < 70f)
                {
                    yield return null; float t = Time.time - t0, x = (float)DragRival.FrontAxle(dragSite, car), v = car.forwardSpeed; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f = car.transform.forward;
                    wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[lane] - q.y, Mathf.Clamp(0.55f * v, 6f, 40f)) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    var clock = run.clock; var me = clock.lane[lane & 1]; var him = clock.lane[(lane ^ 1) & 1]; double now = Time.timeAsDouble; bool onLine = car.OnMark && car.GridNoBurn && me.Staged; if (onLine && float.IsNaN(line)) line = t;
                    string say = DragRun.Prompt ?? "";
                    if (say != prompt)
                    {
                        prompt = say; ready = say.StartsWith("GET READY") ? t : float.NaN; yield return null;
                        if (say != "" && hud != null && hud.centerText != null) { var c = hud.centerText; float w = c.preferredWidth, h = c.preferredHeight; if (w > widest) { widest = w; widestSaid = say; } string clash = DragOver(hud, w, h); if (clash != "") bad++; DragSay($"SEE {name}: {DN(w, "0")} x {DN(h, "0")} \"{say.Replace("\n", " / ")}\"{(clash != "" ? " OVER: " + clash : "")}"); }
                    }
                    if (!early)
                    {
                        Take(0, x > -9f && x < -6f, "rolls_up"); Take(1, prompt.StartsWith("ROLLING") && x > -1.8f, "rolling"); Take(2, onLine && t - line > 0.6f, "on_the_line"); Take(3, !float.IsNaN(ready) && t - ready > 0.5f, "get_ready");
                        Take(4, clock.Running && now > clock.FirstAmber + 0.65, "amber"); Take(5, clock.Running && now > clock.Green + 0.12, "green"); Take(6, me.Gone && now > clock.Green + 1.3, "away");
                    }
                    else { Take(0, him.Red && now > him.Left + 0.12, "other_red"); Take(1, clock.Running && now > clock.Green + 0.15, "your_green"); }
                    if (me.Gone && now > clock.Green + 1.6) break;
                    if (clock.Running) { bool go = now > clock.Green + 0.4; gas = go ? 1f : 0.5f; brk = go ? 0f : 1f; continue; }
                    if (onLine) { brk = t - line > 1.4f ? 1f : 0f; gas = brk > 0f ? 0.5f : 0f; } else if (x < -4.5f) { brk = 0f; gas = v < 3.5f ? 0.45f : 0f; } else gas = brk = 0f;   // (his feet off: it rolls by itself)
                }
                DragSay($"SEE {name}: {shot} pictures, {(run.clock.Running ? "started" : "NEVER STARTED")}");
            }
            DragSay($"SEE widest words {DN(widest, "0")} of 480 (\"{widestSaid.Replace("\n", " / ")}\"), {bad} times something lay over something");
            DragRun.ToolHands = -1; run.rival.ToolReaction = float.NaN; run.Tool = null; ChaseCamera.PreviewView(was); Time.captureDeltaTime = 0f;
        }

        /// <summary>What lies over what: the words, the small tree, every other text and the map, as rectangles in the HUD's own units; and the same with a 4:3 picture's edges.</summary>
        static string DragOver(RaceHUD hud, float w, float h)
        {
            var root = (RectTransform)hud.centerText.canvas.transform; Rect Of(RectTransform r, Vector2? size, TextAnchor at)
            {
                var c = new Vector3[4]; r.GetWorldCorners(c); Vector2 a = root.InverseTransformPoint(c[0]), b = root.InverseTransformPoint(c[2]); if (size == null) return Rect.MinMaxRect(a.x, a.y, b.x, b.y); var s = size.Value;
                float x = (int)at % 3 == 0 ? a.x : (int)at % 3 == 2 ? b.x - s.x : 0.5f * (a.x + b.x - s.x), y = (int)at / 3 == 0 ? b.y - s.y : (int)at / 3 == 2 ? a.y : 0.5f * (a.y + b.y - s.y); return new Rect(x, y, s.x, s.y);
            }
            string bad = ""; var words = Of(hud.centerText.rectTransform, new Vector2(w, h), hud.centerText.alignment); var tree = hud.GetComponentInChildren<HudDragTree>(false);
            if (w > 600f) bad += "the words are wider than a 4:3 picture; "; if (tree == null) return bad; var box = Of((RectTransform)tree.transform, null, TextAnchor.UpperLeft); box.yMin -= 16f;   // (YOU stands under it)
            if (box.Overlaps(words)) bad += "the small tree and the words; "; if (Mathf.Max(Mathf.Abs(box.xMin), Mathf.Abs(box.xMax)) > 316f) bad += "the small tree and a 4:3 picture's edge; ";
            foreach (var t in hud.GetComponentsInChildren<UnityEngine.UI.Text>(false)) if (t != hud.centerText && t.text.Length > 0 && !t.transform.IsChildOf(tree.transform)) { var r = Of(t.rectTransform, new Vector2(t.preferredWidth, t.preferredHeight), t.alignment); if (r.Overlaps(box)) bad += $"the small tree and \"{t.text}\"; "; if (r.Overlaps(words)) bad += $"the words and \"{t.text}\"; "; }
            if (hud.Minimap != null && Of(hud.Minimap.rectTransform, null, TextAnchor.UpperLeft).Overlaps(box)) bad += "the small tree and the map; ";
            return bad;
        }
    }
}
