using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The owner's slides 1 and 10 of 2026-12-30 (evening): the shift that is on is a button to Tony's computer, not a drive; and one
    /// car has one number wherever it is seen. What is on the screen of a game that runs: PhoneFootPlayCheck.RunDesk, PlatePlayCheck.
    /// Part of RunOwner1230.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestOnePlate()
        {
            Line("ONE CAR, ONE NUMBER (owner, 12-30, slide 10)");
            var s = BenchLoad(BenchWorld(100f), out var car);
            string own = PlateLamps.PlateOf(car);
            RaceHandoff.ClearAll();
            RaceHandoff.CarId = car.id;
            Check(own.Length > 0 && PlateLamps.PlayerPlate() == own && PlateLamps.PlayerPlate() == own, "his car's number is its record's, asked twice", own);
            RaceHandoff.CarPlate = "TAPE 1";
            Check(PlateLamps.PlayerPlate() == "TAPE 1", "a tape says which number was driven, whatever he drives today", PlateLamps.PlayerPlate());
            RaceHandoff.ClearAll();
            Check(string.IsNullOrEmpty(RaceHandoff.CarPlate), "and that is gone with the tape");

            Tapes.Header Trip(string plate)
            {
                var h = new Tapes.Header { id = "plate", venueId = "ChimneyRock", venueName = "Chimney Rock", day = 3, playerIndex = 0, ownerId = "career", ownerName = "HIM", plate = plate };
                h.cars.Add(new Tapes.Car { specId = "car0", name = "CAR 0", player = true });
                var times = new List<float> { 0f, 0.1f };
                var frames = new List<List<RaceReplay.Frame>> { new List<RaceReplay.Frame> { new RaceReplay.Frame { rot = Quaternion.identity, lean = Quaternion.identity }, new RaceReplay.Frame { pos = Vector3.forward, rot = Quaternion.identity, lean = Quaternion.identity } } };
                using var ms = new MemoryStream();
                Tapes.Write(ms, h, times, frames);
                ms.Position = 0;
                return Tapes.ReadHeader(ms, out _);
            }
            var got = Trip("VWY-4935");
            Check(got != null && got.plate == "VWY-4935" && got.ownerId == "career", "a tape keeps the number that was driven", got != null ? got.plate : "no header");
            got = Trip("");
            Check(got != null && got.plate == "", "a tape without one says so", got != null ? "\"" + got.plate + "\"" : "no header");
        }

        static void TestShiftButton()
        {
            Line("THE SHIFT STARTS AT TONY'S (owner, 12-30, slide 1)");
            if (TrackCatalog.TownSceneIndex <= 0) { Line("       (this project has no town scene in its list: not asked)"); return; }
            string world = BenchWorld(100f);
            foreach (var (what, size) in HandSizes)
            {
                var s = BenchLoad(world, out var car);
                s.jobFrom = 0;
                for (int d = s.day; d < s.day + 9 && !WorkSchedule.CanClockOn(s); d++) { s.day = d; for (s.slotIndex = 0; s.slotIndex < LifeRules.SlotCount - 1 && !WorkSchedule.CanClockOn(s);) s.slotIndex++; }
                if (!WorkSchedule.CanClockOn(s)) { Check(false, what + ": (the test has a shift)"); return; }
                using (var p = new PageHand("main", size))
                {
                    Check(p.Has("WORK") && p.Has("DRIVE") && p.Overlap("WORK", "DRIVE") == null, what + ": MAIN: GO TO WORK beside DRIVE, none on the other", p.Overlap("WORK", "DRIVE") ?? p.Buttons());
                    Check(p.Press("WORK") && p.Get<string>("tab") == "jobs" && p.Has("now_go_work") && !p.Has("now_drive_work"), what + ": pressed: THE JOB, GO TO WORK, and no drive to it", p.Buttons());
                }
                using (var p = new PageHand("drive", size))
                    Check(p.Has("now_go_work") && !p.Has("now_drive_work"), what + ": the DRIVE page has it on top", p.Buttons());
                s.slotIndex = 0;
                for (int i = 0; i < LifeRules.SlotCount && WorkSchedule.CanClockOn(s); i++) s.slotIndex = i;
                if (WorkSchedule.CanClockOn(s)) continue;
                using (var p = new PageHand("main", size)) Check(!p.Has("WORK") && p.Has("DRIVE"), what + ": no shift: DRIVE alone, as ever", p.Buttons());
            }
        }
    }
}
