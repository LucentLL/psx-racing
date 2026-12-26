"""UPTOWN LOOK, THE PLAIN SIDE (uptown-1224): with PSX_UPTOWN_LOOK off PSX/Lit must be the very code it is without the look.

Takes PSXLit.shader of two versions, puts every keyword set of its first pass through Microsoft's compiler outside Unity (no editor, no
card) and compares text against text: the preprocessed source of every set, and the compiled code of the facade ones.

  py tools/uptown-plain-check.py <Shaders folder A> <Shaders folder B> <work folder> [--all] [--compile] [--look]
      --all      every keyword set (else the facades')      --compile  also compile the facades, vertex and fragment, and compare
      --look     the counter-proof: B with the keyword ON must differ from A
Exit 0 = the same everywhere.
"""
import concurrent.futures as cf, ctypes, glob, itertools, os, re, subprocess, sys
CG = r"C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\Resources\CGIncludes"
FXC = sorted(glob.glob(r"C:\Program Files (x86)\Windows Kits\10\bin\*\x64\fxc.exe"))[-1]
a, b, work = [os.path.abspath(x) for x in sys.argv[1:4]]
ALL, COMPILE, LOOK = (x in sys.argv for x in ("--all", "--compile", "--look"))
ctypes.windll.kernel32.SetProcessAffinityMask(ctypes.windll.kernel32.GetCurrentProcess(), 0xF000)
os.makedirs(work, exist_ok=True)


def program(folder, tag):
    """The first pass as one file: what stands in CGINCLUDE blocks before it, then its CGPROGRAM, behind Unity's two own includes."""
    t = open(os.path.join(folder, "PSXLit.shader"), encoding="utf-8").read()
    first = re.search(r"^\s*CGPROGRAM\s*$", t, re.M)
    shared = "".join(m.group(1) for m in re.finditer(r"^\s*CGINCLUDE\s*$(.*?)^\s*ENDCG", t[:first.start()], re.S | re.M))
    body = t[first.end():t.index("ENDCG", first.end())]
    f = os.path.join(work, tag + ".hlsl")
    open(f, "w", encoding="utf-8", newline="\n").write('#include "HLSLSupport.cginc"\n#include "UnityShaderVariables.cginc"\n' + shared + "\n" + body)
    return f


files = {"a": (program(a, "a"), a), "b": (program(b, "b"), b)}


def fxc(side, keys, stage, api, out, compiled):
    src, folder = files[side]
    d = [f"SHADER_API_{x}=1" for x in api.split("+")] + ["SHADER_TARGET=45", "UNITY_VERSION=60000505", "SHADER_AVAILABLE_COMPUTE=1", "UNITY_ENABLE_REFLECTION_BUFFERS=1",
         "UNITY_USE_DITHER_MASK_FOR_ALPHABLENDED_SHADOWS=1", "UNITY_PBS_USE_BRDF1=1", "UNITY_SPECCUBE_BOX_PROJECTION=1", "UNITY_SPECCUBE_BLENDING=1",
         "SHADER_STAGE_" + ("VERTEX" if stage == "vert" else "FRAGMENT") + "=1"] + [k + "=1" for k in keys]
    if "PROCEDURAL_INSTANCING_ON" in keys: d.append("UNITY_INSTANCING_PROCEDURAL_FUNC=PSXForestSetup")   # (Unity: #pragma instancing_options)
    c = [FXC, "/nologo", "/Gec", "/I", folder, "/I", CG] + [x for k in d for x in ("/D", k)]
    c += ["/T", "vs_5_0" if stage == "vert" else "ps_5_0", "/E", stage, "/Fc", out] if compiled else ["/P", out]
    r = subprocess.run(c + [src], capture_output=True, text=True, creationflags=0x4000)
    return r.returncode, (r.stderr + r.stdout)[-600:]


def text(path):
    """Without #line marks, comments and blank: what the compiler reads."""
    t = open(path, encoding="utf-8", errors="replace").read()
    t = re.sub(r"^\s*#line.*$|^\s*//.*$", "", t, flags=re.M)
    return re.sub(r"\s+", " ", t).strip()


def one(job):
    n, keys, stage, api, compiled = job
    got = []
    for side in "ab":
        out = os.path.join(work, f"{n}_{side}.txt")
        k = keys + (("PSX_UPTOWN_LOOK",) if LOOK and side == "b" else ())
        code, err = fxc(side, k, stage, api, out, compiled)
        if code or not os.path.exists(out):
            return job, None, err
        got.append(text(out)); os.remove(out)
    return job, got[0] == got[1], (len(got[0]), len(got[1]))


kinds = ("", "PSX_ATLAS_RECT", "PSX_FURNITURE", "PSX_FACADE") if ALL else ("PSX_FACADE",)
sets = [tuple(x for x in s if x) for s in itertools.product(kinds, ("", "PSX_SKYVIS"), ("", "INSTANCING_ON", "PROCEDURAL_INSTANCING_ON"),
        ("", "PSX_LODFADE"), ("", "PSX_GROUNDBLEND"), ("", "PSX_ROCKFACE"), ("", "PSX_HD"))]
jobs = [(k, st, api, False) for k in sets for st in ("vert", "frag") for api in ("D3D11", "D3D12", "D3D11+D3D12")]
# (keywords of the fragment alone never reach a vertex shader)
jobs = [j for j in jobs if j[1] == "frag" or not {"PSX_HD", "PSX_GROUNDBLEND", "PSX_ROCKFACE"} & set(j[0])]
if COMPILE:
    jobs += [(k, st, "D3D11", True) for k in (("PSX_FACADE",), ("PSX_FACADE", "PSX_HD"), ("PSX_FACADE", "PSX_SKYVIS", "PSX_HD")) for st in ("vert", "frag") if st == "frag" or "PSX_HD" not in k]
jobs = [(i,) + j for i, j in enumerate(jobs)]
same = bad = failed = 0
with cf.ThreadPoolExecutor(int(os.environ.get("JOBS", "4"))) as pool:
    for job, ok, more in pool.map(one, jobs):
        name = f"{'compiled' if job[4] else 'source'} {job[3]} {job[2]} {' '.join(job[1]) or '(none)'}"
        if ok is None: failed += 1; print("FAILED", name, "|", str(more).strip()[-500:]) if failed < 6 else None
        elif ok: same += 1; print("same  ", name, more[0], "characters") if job[4] or same < 3 else None
        else: bad += 1; print("DIFFER", name, more) if bad < 12 else None
print(f"{len(jobs)} sets: {same} the same, {bad} differ, {failed} did not go through ({sum(1 for j in jobs if j[4])} of them compiled)")
sys.exit(0 if bad == 0 and failed == 0 else 1)
