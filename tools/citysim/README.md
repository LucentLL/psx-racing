# CITYSIM: the city generator without Unity

## What it cannot answer (read this first)

- **Never mix its numbers with Unity's.** Compare OLD against NEW with BOTH sides from citysim, on the same runtime.
- **No pictures, no play mode, no physics.** Cameras render nothing, rays hit nothing, `Update` never runs. A tool that needs a
  picture, a drive or a ray cast gives an empty or wrong answer here, without always saying so.
- **No pack models.** House, trailer, tower and restaurant prefabs, street-prop models and baked meshes are not loaded; their tiles
  stand without them. The generator's own houses, kerbs, signs, poles and trees are there.
- **No texture generation.** `PSXRacingBuilder.EnsureCityTextures` is skipped. Materials and textures are read as the sandbox
  (`-Project`) last made them: a new material slot is missing until a Unity run has made it. PNG only.
- **It does not match Unity to the last bit yet.** On Mono, 2,736 of 8,701 meshes still differ (881 of them by less than 1 mm).
  On .NET 8 nearly every mesh differs slightly. An identity check against a Unity dump therefore still needs Unity.
  Old code against new code, both in citysim on the same runtime, is a fair identity check.
- **It is not the bake gate.** Pictures, drives and the final identity check stay with Unity.

## Known faults of this version

- **Jobs write into your checkout.** What a job writes beside `Assets` (`city_linegate.*`, `PSXRacing_*.txt`) lands in the first
  folder of `CITYSIM_ROOTS`. Move those files away before you commit. Set the tool's own output folder where it has one (`PSX_FC_DIR`).
- **Do not start several runs at once with an empty cache folder.** Four runs started together lost their materials (log line
  `CityKit.slots: Could not find a part of the path`; the skyline was missing too). Run one first, then the rest.
- **The line gate runs in one process.** Only the identity dump (`citysim.ps1 -Workers`) and the census (`PSX_FC_PART=k/n`, one
  process a part) can be split.

## How close it is, measured on 2026-12-21

| Check | Runtime | Result |
|---|---|---|
| Identity, 293 tiles, every bit, against Unity's `lanes/ti_off.txt` (94e6e9fe) | Mono | 5,965 of 8,701 meshes identical; no tile identical in every mesh |
| Fault census, lanes' 150 places, switch off | .NET 8 | 81 rows equal, 69 slightly different. Open seams 6,974 m against 6,644 (5 % high), gaps 56.2 against 58.4 m (4 % low), overlap 486.9 against 486.6 m2, steps 1,081 against 1,077 m, line ends 272 against 274 |
| Line gate, lanes' 30 tiles, switch off | .NET 8 | 375 failures against 370; 363 the same fault within 3 m, 7 only in Unity, 12 only here |

## Time

Measured on a machine full of other jobs: 33 s to the first tile on .NET 8 and 103 s on Mono; the 150-place census 71 s in all; the
30-tile line gate 176 s in all. Nothing has been timed on a free machine.

Whole city, **estimated, never run**, from the rates in Unity's own logs (0.15 s a tile, 0.033 s a census place):

- Census, 35,943 places and about 13,000 tile builds: some 3,200 s of work, so 5 to 8 minutes with 12 processes (`PSX_FC_PART=0/12` to
  `11/12`) on a free machine.
- Line gate, 10,626 tiles: about 27 minutes in its one process, no better than Unity, until its tiles are built by several processes.

## Use

    tools\citysim\build.ps1 -Source <worktree> -Out <folder>       compile (again only when a source changed)
    tools\citysim.ps1 -Identity -Source <worktree> -Out <folder>   300 tiles hashed; -Compare other.txt compares two dumps
    citysim.exe run -method Namespace.Class.Method                 any static editor job that reads meshes

`citysim.ps1` sets the environment the program needs (`MONO_PATH`, `CITYSIM_LIBS`, `CITYSIM_ROOTS`, `CITYSIM_CACHE`); look there when
calling `citysim.exe` by hand. `CITYSIM_ROOTS` is `<checkout>;<sandbox>`: the code's own data first, then generated materials and
textures. `-Census`, `-LineGate` and `-Method` of `citysim.ps1` are not wired up yet: use `citysim.exe run`.

Every run and compile puts itself below normal priority; compiles take 6 cores at most.

## How it works

- `build.ps1` compiles the whole game and its editor tools with the compiler inside the Unity install.
- `relink/` points references to Unity's scene objects at `engine/`, a small stand-in (GameObject, Mesh, Material, Resources ...).
  Vectors, `Mathf`, colours and the other value types stay Unity's own, unmodified, read from the installed editor.
- `run/` is the program. The same program runs on Unity's own Mono and on the .NET 8 inside the Unity install.
