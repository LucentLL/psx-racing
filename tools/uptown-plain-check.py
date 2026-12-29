"""UPTOWN LOOK, THE PLAIN SIDE (uptown-1224): with PSX_UPTOWN_LOOK off PSX/Lit must be the very code it is without the look.

Takes PSXLit.shader of two versions, puts every keyword set of its first pass through Microsoft's compiler outside Unity (no editor, no
card) and compares text against text: the preprocessed source of every set, and the compiled code of the facade ones.

  py tools/uptown-plain-check.py <Shaders folder A> <Shaders folder B> <work folder> [--all] [--compile] [--look] [--rest]
      --all      every keyword set (else the facades')      --compile  also compile the facades, vertex and fragment, and compare
      --look     the counter-proof: B with the keyword ON must differ from A
      --rest     (uptown4 12-29, the night air: PSX_CLT_AIR, PSX_CLT_NIGHT) instead of that pass: every other pass of PSX/Lit and every
                 pass of PSX/Sky, PSX/Halo and PSX/Blit, all their keyword sets without the two; with --look the same with them ON
Exit 0 = the same everywhere.
"""
import concurrent.futures as cf, ctypes, glob, itertools, os, re, subprocess, sys
CG = r"C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\Resources\CGIncludes"
FXC = sorted(glob.glob(r"C:\Program Files (x86)\Windows Kits\10\bin\*\x64\fxc.exe"))[-1]
a, b, work = [os.path.abspath(x) for x in sys.argv[1:4]]
ALL, COMPILE, LOOK, REST = (x in sys.argv for x in ("--all", "--compile", "--look", "--rest"))
ctypes.windll.kernel32.SetProcessAffinityMask(ctypes.windll.kernel32.GetCurrentProcess(), 0xF000)
os.makedirs(work, exist_ok=True)


def program(folder, tag, shader="PSXLit.shader", nth=0):
    """A pass (the first) as one file: what stands in CGINCLUDE blocks before it, then its CGPROGRAM, behind Unity's two own includes."""
    t = open(os.path.join(folder, shader), encoding="utf-8").read()
    first = list(re.finditer(r"^\s*CGPROGRAM\s*$", t, re.M))[nth]
    shared = "".join(m.group(1) for m in re.finditer(r"^\s*CGINCLUDE\s*$(.*?)^\s*ENDCG", t[:first.start()], re.S | re.M))
    body = t[first.end():t.index("ENDCG", first.end())]
    f = os.path.join(work, tag + ".hlsl")
    open(f, "w", encoding="utf-8", newline="\n").write('#include "HLSLSupport.cginc"\n#include "UnityShaderVariables.cginc"\n' + shared + "\n" + body)
    return f


files = {"a": (program(a, "a"), a), "b": (program(b, "b"), b)}


def fxc(side, keys, stage, api, out, compiled, entry=None):
    src, folder = files[side]
    d = [f"SHADER_API_{x}=1" for x in api.split("+")] + ["SHADER_TARGET=45", "UNITY_VERSION=60000505", "SHADER_AVAILABLE_COMPUTE=1", "UNITY_ENABLE_REFLECTION_BUFFERS=1",
         "UNITY_USE_DITHER_MASK_FOR_ALPHABLENDED_SHADOWS=1", "UNITY_PBS_USE_BRDF1=1", "UNITY_SPECCUBE_BOX_PROJECTION=1", "UNITY_SPECCUBE_BLENDING=1",
         "SHADER_STAGE_" + ("VERTEX" if stage == "vert" else "FRAGMENT") + "=1"] + [k + "=1" for k in keys]
    if "PROCEDURAL_INSTANCING_ON" in keys: d.append("UNITY_INSTANCING_PROCEDURAL_FUNC=PSXForestSetup")   # (Unity: #pragma instancing_options)
    c = [FXC, "/nologo", "/Gec", "/I", folder, "/I", CG] + [x for k in d for x in ("/D", k)]
    c += ["/T", "vs_5_0" if stage == "vert" else "ps_5_0", "/E", entry or stage, "/Fc", out] if compiled else ["/P", out]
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


if REST:
    AIR = ("PSX_CLT_AIR", "PSX_CLT_NIGHT"); same = bad = failed = 0; todo = []
    for shader in ("PSXLit.shader", "PSXSky.shader", "PSXHalo.shader", "PSXBlit.shader"):
        many = len(re.findall(r"^\s*CGPROGRAM\s*$", open(os.path.join(b, shader), encoding="utf-8").read(), re.M))
        for nth in range(1 if shader == "PSXLit.shader" else 0, many):
            tag = f"{shader[:-7]}{nth}"; files["a" + tag], files["b" + tag] = (program(a, "a" + tag, shader, nth), a), (program(b, "b" + tag, shader, nth), b)
            code = open(files["b" + tag][0], encoding="utf-8").read(); entry = {s: re.search(r"#pragma\s+" + w + r"\s+(\w+)", code).group(1) for s, w in (("vert", "vertex"), ("frag", "fragment"))}
            axes = [[k if k.strip("_") else "" for k in m.split()] for m in re.findall(r"#pragma\s+(?:multi_compile|shader_feature)(?:_local)?(?:_vertex|_fragment)?\s+([^/\n]*)", code)]
            axes = [x for x in axes if x and not set(x) & set(AIR)]
            for s in itertools.product(*axes): todo += [(tag, tuple(k for k in s if k), st, entry[st]) for st in ("vert", "frag")]
    def rest(job):
        tag, keys, stage, entry = job; got = []
        for side in "ab":
            out = os.path.join(work, f"{side}{abs(hash(job))}.txt"); code, err = fxc(side + tag, keys + (AIR if LOOK and side == "b" else ()), stage, "D3D11", out, False, entry)
            if code or not os.path.exists(out): return job, None, err
            got.append(text(out)); os.remove(out)
        return job, got[0] == got[1], (len(got[0]), len(got[1]))
    with cf.ThreadPoolExecutor(int(os.environ.get("JOBS", "4"))) as pool:
        for job, ok, more in pool.map(rest, todo):
            if ok is None: failed += 1; print("FAILED", job, str(more).strip()[-400:])
            elif ok: same += 1
            else: bad += 1; print("DIFFER", job, more) if bad < 40 else None
    print(f"{len(todo)} sets of the other passes: {same} the same, {bad} differ, {failed} did not go through"); sys.exit(0 if bad == 0 and failed == 0 else 1)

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
