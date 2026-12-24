using System;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY'S LOAD, TIMED AND HASHED (loadheights, 2026-12-24). A console job (tools/citysim, or Unity -batchmode
    /// -nographics -quit -executeMethod PSXRacing.EditorTools.CityHeightsProof.RunLoad):
    /// loads Charlotte as a player does (no bake-only plan), writes how long each part took and two lists of
    /// <see cref="CityStateHash"/> - every field of the city's classes, of the map and of its roads - after the junction
    /// trims, and after the tables CityWorld makes from them. Run it once with the solve and once with
    /// PSX_ROADHEIGHTS=1 (the heights from the file): equal lists are the same city. PSX_HEIGHTSPROOF_OUT = the folder
    /// and name the lists begin with.
    /// </summary>
    public static class CityHeightsProof
    {
        static string Out => Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_OUT") ?? "cityheights";

        /// <summary>The tiles themselves: CityTileIdentity's list of every mesh of PSX_TI_N tiles, on the city as
        /// <see cref="RunLoad"/> loads it (PSX_TI_TAG names the list). Solved and read from the file: the same list.</summary>
        public static void RunTiles()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_EDITORVIEW") != "1";
            CityTileIdentity.Run();
        }

        public static void RunLoad()
        {
            var sb = new StringBuilder();
            var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
            void Lap(string what) { double t = clock.Elapsed.TotalMilliseconds; string l = $"{what}\t{t - last:0} ms"; sb.AppendLine(l); Debug.Log("[HEIGHTSPROOF] " + l); last = clock.Elapsed.TotalMilliseconds; }
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);   // (the console program runs no InitializeOnLoad: who answers for the fingerprint)
            CityMeshes.PlayerViewForTools = Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_EDITORVIEW") != "1";
            var map = CityMap.Get();
            Lap("CityMap.Get");
            var trims = CityWorld.TrimsFor(map);
            Lap("CityWorld.TrimsFor");
            sb.AppendLine($"  heights {(CityHeights.FromFile ? $"FROM THE FILE: unpack {CityHeights.UnpackMs:0} ms, read {CityHeights.ReadMs:0} ms" : "SOLVED (" + CityHeights.Why + ")")}; parse {CityMap.LastParseMs:0} ms, solve {CityMap.LastSolveMs:0} ms; {CityElevation.LastSolvePhases}; seats found in {CityElevation.SeatPrepMs} ms");
            File.WriteAllLines(Out + "_1trims.txt", CityStateHash.Dump(map));
            Lap("(state written)");
            CityBuildings.Precompute(map);
            Lap("CityBuildings.Precompute");
            CityPoles.Warm(map);
            Lap("CityPoles.Warm");
            CitySigns.Warm(map);
            Lap("CitySigns.Warm");
            CitySignals.AnyIn(map, trims, 0, 0);
            Lap("CitySignals.AnyIn");
            File.WriteAllLines(Out + "_2world.txt", CityStateHash.Dump(map));
            Lap("(state written)");
            File.WriteAllText(Out + "_times.txt", sb.ToString());
            // the texts with clock readings in them, to be compared with the readings struck out
            var rt = new StringBuilder();
            foreach (var r in CityStateFormat.Roots())
            {
                if (!CityStateFormat.Reports.Contains(r.Name)) continue;
                var v = r.f.GetValue(r.Target(map));
                var get = v?.GetType().GetMethod("Get", Type.EmptyTypes);   // (CityMeshes.DivText)
                rt.AppendLine(r.Name + "\t" + (get != null ? get.Invoke(v, null) : v));
            }
            File.WriteAllText(Out + "_3reports.txt", rt.ToString());
        }
    }
}
