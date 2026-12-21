# CITYSIM: the city generator without Unity

## What it cannot answer (read this first)

- **Never mix its numbers with Unity's.** Compare OLD against NEW with BOTH sides from citysim, on the same runtime.
- **No pictures, no play mode, no physics.** Cameras render nothing, rays hit nothing, `Update` never runs. A tool that needs a
  picture, a drive or a ray cast gives an empty or wrong answer here, without always saying so.
- **No pack models.** House, trailer, tower and restaurant prefabs, street-prop models and baked meshes are not loaded; their tiles
  stand without them. The generator's own houses, kerbs, signs, poles and trees are there.
- **No texture generation.** `PSXRacingBuilder.EnsureCityTextures` is skipped. Materials and textures are read as the sandbox
  (`-Project`) last made them: a new material slot is missing until a Unity run has made it. PNG only.
- **.NET 8 (`-Runtime core`) is not Unity to the last bit.** It rounds floats where Unity's Mono keeps double precision. It is several
  times faster. Mono (`-Runtime mono`) is the one to use for identity against a Unity dump.
- **It is not the bake gate.** Pictures, drives and the final identity check stay with Unity.

How close it is, measured (each line names its run):

| Check | Runtime | Result |
|---|---|---|
| Identity, 293 tiles, every bit, against Unity's `lanes/ti_off.txt` (94e6e9fe) | Mono, 646d86c1 | 5,965 of 8,701 meshes identical |
| Fault census, lanes' 150 places, switch off | .NET 8, 646d86c1 | 81 rows equal, 69 slightly different; open seams 5 % high, gaps 4 % low, the rest within 1 % except small counts |
| Line gate, lanes' 30 tiles, switch off | .NET 8, 646d86c1 | 375 failures against 370; 363 the same fault at the same place |

## Use

    tools\citysim\build.ps1 -Source <worktree> -Out <folder>       compile (again only when a source changed)
    tools\citysim.ps1 -Identity -Source <worktree> -Out <folder>   300 tiles hashed; -Compare other.txt compares two dumps
    citysim.exe run -method Namespace.Class.Method                 any static editor job that reads meshes

`citysim.ps1` sets the environment the program needs (`MONO_PATH`, `CITYSIM_LIBS`, `CITYSIM_ROOTS`, `CITYSIM_CACHE`); look there when
calling `citysim.exe` by hand. `CITYSIM_ROOTS` is `<checkout>;<sandbox>`: code data first, then generated materials and textures.
Neither is ever written: what a job writes beside `Assets` goes under `-outroot`.

Every run and compile puts itself below normal priority; compiles take 6 cores at most.

## How it works

- `build.ps1` compiles the whole game and its editor tools with the compiler inside the Unity install.
- `relink/` points references to Unity's scene objects at `engine/`, a small stand-in (GameObject, Mesh, Material, Resources ...).
  Vectors, `Mathf`, colours and the other value types stay Unity's own, unmodified, read from the installed editor.
- `run/` is the program. On Mono it is Unity's own runtime with Unity's own class library.
- `run/LikeTheEditor.cs`: Mono inlines `Mathf` calls only once `Mathf`'s static constructor has run, and an inlined float result keeps
  double precision. The classes the editor has ready at that point are made ready here too.
