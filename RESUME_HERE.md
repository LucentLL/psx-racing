# RESUME HERE: the e-brake lever and the shift knob move with the hand

Branch cockpit154-1231, from 27896000. Stopped 12-31 22:10 by the coordinator (carsbox goes to CIVIC).
**No game code is written yet. Nothing in Assets has changed, nothing has run in Unity.** What is done: the parts are
found, the way they move is worked out and seen in offline pictures. Delete this file when the work is done.

## The result so far
Both levers can be separated cleanly, LHD and RHD (one shared mesh). No hole: the console and both frames go on under them.
Prototype: `node tools/cockpit-levers/lev.js` (cut, weights, poses, lev.bmp) and `lev2.js` (with the hand, clearances).
They read CockpitSrc/v08_geo.bytes and arms_geo.bytes from sandboxes/carsbox; change the path in geo.js and lev2.js if
carsbox is gone.

## The cut (part "cabin", meters from the eye = model minus layout.eye: right, up, ahead)
Pieces = triangles joined by shared vertices (no weld). A piece belongs if it lies wholly in the box:
- shifter: box (0.315,-0.612,0.455)-(0.475,-0.495,0.655), all leather pieces and those narrower than 0.1 m. 680 triangles.
  The three frames round the boot (0.13 m wide) stay.
- hand brake: box (0.250,-0.70,0.345)-(0.311,-0.55,0.675), all leather and every piece that starts ahead of 0.48.
  322 triangles. The abs ring round the gaiter stays.
- These are ALL 860 leather triangles of the cabin: its leather submesh goes away. Turn the few moving abs faces into
  "solid" (vertex colour kept, alpha 151 = the abs tile's mean roughness): then one mesh with solid + leather = one more
  draw net in the color pass, one more in the PSXCarSeen pass. Two in all, as allowed.
- Fewer triangles than expected, or no soft piece with two edge loops: cut nothing, everything as before.

## How they move (one mesh, its vertices turned on the processor only while something moves)
- Weight 1 for hard parts. Boot and gaiter: the longest open edge loop 0, the other loops and all within 12 mm of them 1,
  between them smoothed over the edges (400 rounds). Vertex = turn by weight x angle about the pivot, normal and tangent too.
- Knob: pivot (0.3985,-0.680,0.557), radius 0.155. The modelled place is not the middle: middle = 20 mm back, throw
  26 mm each way, 17 mm between the gates. 1/3/5 ahead, 2/4/6 back; R under 5 on a five-speed, right and ahead on a
  six-speed, left and ahead on a four-speed. Automatic: middle = D, ahead = R. In an RHD car the sideways way is negated
  (the cabin is mirrored, the shift pattern is not). About 0.2 s along the gates, corners through the middle.
- Lever: pivot (0.280,-0.643,0.385), about x, 22 degrees up. About 0.14 s up, 0.16 s down.

## The hand
- KnobAt is wrong: the hand hovers 4 cm over the knob. New: (0.398,-0.535,0.605) = 3 mm under the palm, clear of cabin and
  boot in every gear.
- LeverAt stays; the hand sinks 12 to 15 mm onto the grip while the lever comes up the first 5 to 8 degrees (flush in its
  slot there is no room for the fingers; at 0 degrees they are 6 mm in the console, as today).
- The place and turn of both follow the part (AwayPose). Hand on the lever to the knob: 2.6 cm at least, any gear.

## Still to write
1. `Scripts/CockpitLevers.cs`: the cut, weights, mesh, gates, pull. LAB row `levers` (env PSX_LEVERS, ON; OFF = both stand
   still at the modelled place), in LabSwitches and LabThemes beside `boxlight`.
2. CockpitModel.Read: keep Part.mesh WHOLE (DamageCabin draws it from outside, through broken windows); add a cut mesh for
   the cockpit, and make rhdMesh (LabelsTurned) from the cut one. CabinMesh(rhd) gives the cut ones.
3. CockpitInterior: place the cut cabin with its own materials, the levers' renderer under `model`, keep it out of the
   windscreen's reflection, tell it RHD in Apply. Off with the cabin when the camera is outside (CollectRenderers does it).
4. CockpitArms: after Plan.Step the levers step. Knob moves when the hand is on it (Away, phase 2, not brake, not lets).
   Lever up when the hand is on it, and a short tap still gets one full pull; the hand leaves only when the lever is down
   (StepAway case 2; HoldBoxes waits for it too). A reach also when the gear goes to or from R, and by hand / automatic.
   Coming back into the cockpit view: knob straight to its gear, no reach.
5. Check: CockpitLookPlayCheck.Arms and Run, LAB self-test, then the sheet: lever down / up, knob in 1st / 2nd / 5th,
   LHD and RHD, merged with PEOPLE's branch. Look at the gaiter's collar: in the prototype a few dark corners of the
   plastic shank still show through the leather there at 22 degrees (only looks; push the leather out 1 mm).
