#!/usr/bin/env python3
"""SRP BATCHER: is every shader that draws the world compatible, and make it so (srpbatch-1221, 2026-12-21).

WHY. Unity's SRP batcher keeps each material's numbers in a buffer of its own on the GPU, so a draw with another
material of the same shader costs almost nothing on the CPU. It only does that for a shader whose material properties
are ALL declared in one constant buffer named UnityPerMaterial, the same one in every pass. Until this round no
shader of the game had one: about 1,050 set-pass calls a frame in Charlotte were paid in full.

ONE number declared outside the block switches the whole shader back to the slow path WITHOUT A WORD: the picture is
the same, only the frame time goes. So after adding a property to a shader, or merging a branch that did:

    py tools/srpbatch.py                     check every shader (exit code 1 = something fell out)
    py tools/srpbatch.py --fix PSXLit.shader  move what fell out into the block
    py tools/srpbatch.py --dir <folder> ...   the same for a folder of shaders somewhere else

A MERGE CONFLICT in a shader's declarations: keep BOTH sides (git merge-file --union mine base theirs), then --fix: it
takes the numbers that came back beside the code out again and moves the new ones into the block. THEN LOOK: a union of
two branches that both add a function at one spot can swallow one closing brace (snow2 + grass3 did, 12-21).

THE RULES it checks, for each shader with a block:
  * every property of the Properties list that the code reads as a number is declared in the block and nowhere else
    (textures, samplers and globals stay outside);
  * a number a SCRIPT sets on a material is NAMED in Properties like any other. That rules out arrays: they cannot be
    named there; measured 12-23, with the batcher on a float array reads 0 or leftover memory (brick buildings of
    Charlotte changed to a glass look), and new Material(source) loses arrays, batcher or not. Write name0, name1 ... as
    vectors instead;
  * the block sits in a CGINCLUDE right after Properties, so every pass has the same one by construction.
  * a shader with NO block must name at least one number that it reads, if a script sets numbers on its material: with
    none named Unity may take it for compatible, and then what the script set never arrives (measured 12-23, PSX/LampCone's case);
  * no script calls Set...Array on a material for a number that a shader with a block reads.

A property that only sets render state (_Cull in "Cull [_Cull]") needs no declaration at all.
"""
import os, re, sys, glob

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SH = os.path.join(ROOT, "Assets", "PSXRacing", "Shaders")

BEGIN = "    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ===="
END = "    // ==== END OF THE MATERIAL'S OWN BUFFER ===="

# shaders that draw the world, its cars and its lights: these must be compatible
WORLD = ["PSXLit.shader", "PSXLitTransparent.shader", "PSXWater.shader", "PSXCarPaint.shader", "PSXCarLens.shader",
         "PSXGlow.shader", "PSXHalo.shader", "PSXDecal.shader", "PSXShadow.shader", "PSXZoneLine.shader",
         "PSXPropEmit.shader", "PSXBeam.shader", "PSXDeckRoom.shader",
         "PSXBehindGlass.shader", "PSXBehindGlassDepth.shader"]
# left on the old path on purpose: PSX/Cabin (the player's own cockpit, a dozen draws; its trim takes arrays from a
# script), PSX/Rain (one draw), the full-screen and sky shaders (one draw each)

# drawn over the whole screen by a blit, never by a renderer: the batcher has no part in them
SCREEN = {"PSXBlit.shader", "PSXCamcorder.shader", "PSXEnvPano.shader", "PSXHalation.shader", "PSXLens.shader",
          "PSXSkyEquirect.shader", "PSXSpeedBlur.shader", "PSXSunGlare.shader", "PSXVolClouds.shader", "PSXWaterDepthCopy.shader"}

# numbers scripts set on a MATERIAL that the shader does not name as a property: none is allowed any more (THE RULES)
EXTRA = {}

NUM = r"float|half|fixed|int|uint|bool|float[234]|half[234]|fixed[234]|float4x4|float3x3"
DECL = re.compile(r"^([ \t]*)(?:uniform[ \t]+)?(" + NUM + r")[ \t]+(_\w+[^;(){}=]*);([^\r\n]*)(?=\r?\n|\Z)", re.M)


def read(p):
    with open(p, "rb") as f:
        return f.read().decode("utf-8", "surrogateescape")


def write(p, s):
    with open(p, "wb") as f:
        f.write(s.encode("utf-8", "surrogateescape"))


def blank(s):
    """Comments turned to spaces, every offset kept."""
    out = re.sub(r"/\*.*?\*/", lambda m: re.sub(r"[^\r\n]", " ", m.group(0)), s, flags=re.S)
    return re.sub(r"//[^\r\n]*", lambda m: " " * len(m.group(0)), out)


def close_of(s, i):
    """The index of the brace that closes the one at i."""
    d = 0
    for k in range(i, len(s)):
        if s[k] == "{":
            d += 1
        elif s[k] == "}":
            d -= 1
            if d == 0:
                return k
    raise ValueError("no closing brace")


def properties(b):
    """(name -> type, index just after the Properties block) of a shader with comments blanked."""
    m = re.search(r"\bProperties\b\s*\{", b)
    if not m:
        return {}, None
    j = b.index("{", m.start())
    # a default like "white" {} has braces of its own: close_of counts them
    k = close_of(b, j)
    p = {}
    for q in re.finditer(r"(_\w+)\s*\(\s*\"[^\"]*\"\s*,\s*(\w+)", b[j:k]):
        p[q.group(1)] = q.group(2)
    return p, k + 1


TEX = ("2D", "2DArray", "3D", "Cube", "CubeArray", "Any")


def wanted(name, props):
    """Is this declared number the material's? (a property, or a texture property's _ST / _TexelSize / _HDR)"""
    if name in props:
        return props[name] not in TEX
    for s in ("_ST", "_TexelSize", "_HDR"):
        if name.endswith(s) and props.get(name[: -len(s)]) in TEX:
            return True
    return False


def names(stmt):
    out = []
    for n in stmt.split(","):
        q = re.match(r"\s*(_\w+)\s*((?:\[\s*\w+\s*\])*)", n)
        if q:
            out.append((q.group(1), q.group(2).replace(" ", "")))
    return out


def block_span(s):
    i = s.find(BEGIN)
    if i < 0:
        return None
    j = s.index(END, i) + len(END)
    return i, j


def includes(name, seen, top=None):
    p = os.path.join(SH, name)
    if name in seen or not os.path.isfile(p):
        return
    seen[name] = blank(read(p))
    for m in re.finditer(r"#include\s+\"(PSX\w+\.cginc)\"", seen[name]):
        includes(m.group(1), seen)


def guarded(b, pos):
    """Is the declaration at pos inside  #ifndef PSX_BLOCK_... ?  (an include shared by shaders with and without one)"""
    d = 0
    for m in reversed(list(re.finditer(r"^[ \t]*#[ \t]*(ifndef|ifdef|if|endif)\b[ \t]*(\w*)", b[:pos], re.M))):
        if m.group(1) == "endif":
            d += 1
        elif d > 0:
            d -= 1
        elif m.group(1) == "ifndef" and m.group(2).startswith("PSX_BLOCK_"):
            return m.group(2)
    return None


def check(fn, say):
    p = os.path.join(SH, fn)
    s = read(p)
    b = blank(s)
    props, end = properties(b)
    bad = 0
    span = block_span(s)
    if not span:
        used = [n for n in props if props[n] not in TEX and re.search(r"\b" + n + r"\b", b[end:] if end else "")]
        if used:
            say("%-28s NO BLOCK (%d numbers)" % (fn, len(used)))
            return 1
        say("%-28s nothing to declare" % fn)
        return 0
    inside = {}
    for m in DECL.finditer(b[span[0]:span[1]]):
        for n, arr in names(m.group(3)):
            if n in inside:
                say("%-28s %s twice in the block" % (fn, n)); bad += 1
            inside[n] = (m.group(2), arr)
            if arr:
                say("%-28s %s%s is an ARRAY in the block: write it as named vectors" % (fn, n, arr)); bad += 1
            elif not wanted(n, props):
                say("%-28s %s is in the block and not in Properties: name it there" % (fn, n)); bad += 1
    # the shader's own code outside the block
    out = b[:span[0]] + " " * (span[1] - span[0]) + b[span[1]:]
    for m in DECL.finditer(out, end):
        for n, arr in names(m.group(3)):
            if wanted(n, props) or n in EXTRA.get(fn, []):
                say("%-28s %s is declared OUTSIDE the block (line %d)" % (fn, n, out[:m.start()].count("\n") + 1)); bad += 1
    seen = {}
    for m in re.finditer(r"#include\s+\"(PSX\w+\.cginc)\"", b):
        includes(m.group(1), seen)
    for inc, t in sorted(seen.items()):
        for m in DECL.finditer(t):
            for n, arr in names(m.group(3)):
                if not (wanted(n, props) or n in EXTRA.get(fn, [])):
                    continue
                g = guarded(t, m.start())
                if g is None:
                    say("%-28s %s is declared in %s (line %d) with no #ifndef PSX_BLOCK_ guard" % (fn, n, inc, t[:m.start()].count("\n") + 1)); bad += 1
                elif not re.search(r"#define\s+" + g + r"\b", b):
                    say("%-28s %s: the block does not define %s" % (fn, n, g)); bad += 1
    code = b[end:] + " ".join(seen.values())
    for n, t in props.items():
        if t in TEX:
            continue
        uses = len(re.findall(r"\b" + n + r"\b", re.sub(r"\[\s*" + n + r"\s*\]", " ", code)))
        if n not in inside and uses:
            say("%-28s %s is read and not in the block" % (fn, n)); bad += 1
    for n in EXTRA.get(fn, []):
        if n not in inside:
            say("%-28s %s (set on materials by a script) is not in the block" % (fn, n)); bad += 1
    if not bad:
        say("%-28s ok, %d numbers in the block" % (fn, len(inside)))
    return bad


def guard(fn, say):
    """A material number of this shader declared bare in an include: put it inside #ifndef PSX_BLOCK_<NAME>, so the
    include still serves a shader without a block and the block's own #define takes it out here."""
    b = blank(read(os.path.join(SH, fn)))
    props, end = properties(b)
    seen = {}
    for m in re.finditer(r"#include\s+\"(PSX\w+\.cginc)\"", b):
        includes(m.group(1), seen)
    for inc in sorted(seen):
        p = os.path.join(SH, inc)
        s = read(p); t = blank(s)
        nl = "\r\n" if "\r\n" in s else "\n"
        cuts = []
        for m in DECL.finditer(t):
            ns = names(m.group(3))
            mine = [(n, a) for n, a in ns if wanted(n, props) or n in EXTRA.get(fn, [])]
            if not mine or guarded(t, m.start()):
                continue
            rest = [x for x in ns if x not in mine]
            out = "" if not rest else "%s%s %s;" % (m.group(1), m.group(2), ", ".join(n + a for n, a in rest)) + nl
            g = "PSX_BLOCK_" + mine[0][0].strip("_").upper()
            note = s[m.start(4):m.end(4)].rstrip()
            out += "#ifndef %s   // (in the material block of a shader that has one: tools/srpbatch.py)" % g + nl
            out += "%s%s %s;%s" % (m.group(1), m.group(2), ", ".join(n + a for n, a in mine), note) + nl + "#endif"
            cuts.append((m.start(), m.end(), out))
        for x, y, out in reversed(cuts):
            s = s[:x] + out + s[y:]
        if cuts:
            write(p, s)
            say("%s: %d declaration(s) guarded for %s" % (inc, len(cuts), fn))


def fix(fn, say):
    guard(fn, say)
    p = os.path.join(SH, fn)
    s = read(p)
    nl = "\r\n" if "\r\n" in s else "\n"
    props, end = properties(blank(s))
    if end is None:
        say("%s has no Properties" % fn); return
    old = []          # what the block already holds, line for line
    span = block_span(s)
    if span:
        body = s[span[0]:span[1]]
        a = body.index("CBUFFER_START(UnityPerMaterial)") + len("CBUFFER_START(UnityPerMaterial)")
        old = [l for l in body[a:body.rindex("CBUFFER_END")].splitlines() if l.strip()]
        pre = [l for l in body[:a].splitlines() if re.match(r"\s*#define\s+PSX_BLOCK_", l)]
    else:
        pre = []
    moved = []
    b = blank(s)
    if span:
        b = b[:span[0]] + " " * (span[1] - span[0]) + b[span[1]:]
    have = set(n for l in old for m in DECL.finditer(blank(l)) for n, _ in names(m.group(3)))
    cuts = []
    for m in DECL.finditer(b, end):
        ns = names(m.group(3))
        mine = [(n, a) for n, a in ns if wanted(n, props) or n in EXTRA.get(fn, [])]
        if not mine:
            continue
        rest = [(n, a) for n, a in ns if (n, a) not in mine]
        note = s[m.start(4):m.end(4)].rstrip()
        fresh = [(n, a) for n, a in mine if n not in have]
        if fresh:
            moved.append("        %s %s;%s" % (m.group(2), ", ".join(n + a for n, a in fresh), note))
            have.update(n for n, _ in fresh)
        keep = "" if not rest else "%s%s %s;" % (m.group(1), m.group(2), ", ".join(n + a for n, a in rest))
        e = m.end()
        if not keep:      # the whole line goes, its end too
            if s.startswith("\r\n", e): e += 2
            elif s.startswith("\n", e): e += 1
        cuts.append((m.start(), e, keep))
    seen = {}
    for m in re.finditer(r"#include\s+\"(PSX\w+\.cginc)\"", b):
        includes(m.group(1), seen)
    for inc, t in sorted(seen.items()):
        for m in DECL.finditer(t):
            for n, a in names(m.group(3)):
                if not (wanted(n, props) or n in EXTRA.get(fn, [])):
                    continue
                g = guarded(t, m.start())
                if g is None:
                    say("%s: %s sits in %s without an #ifndef PSX_BLOCK_ guard: add one by hand" % (fn, n, inc)); continue
                d = "    #define %s 1   // %s declares it for a shader with no block" % (g, inc)
                if not any(g in l for l in pre): pre.append(d)
                if n not in have:
                    moved.append("        %s %s;" % (m.group(2), n + a)); have.add(n)
    if not moved and not cuts and span:
        say("%s: nothing to move" % fn); return
    for a, e, keep in reversed(cuts):
        s = s[:a] + keep + s[e:]
    lines = [BEGIN,
             "    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then",
             "    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,",
             "    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.",
             "    CGINCLUDE"] + pre + ["    CBUFFER_START(UnityPerMaterial)"] + old + moved + ["    CBUFFER_END", "    ENDCG", END]
    text = nl.join(lines)
    span = block_span(s)
    if span:
        s = s[:span[0]] + text + s[span[1]:]
    else:
        s = s[:end] + nl + text + s[end:]
    write(p, s)
    say("%s: %d lines moved into the block" % (fn, len(moved)))


SETID = re.compile(r"(\w+)\s*=\s*Shader\.PropertyToID\(\s*\"(_\w+)\"\s*\)")
SETCALL = re.compile(r"([\w.\[\]]+)\s*\.\s*Set(Float|Vector|Color|Int|Integer|Matrix|FloatArray|VectorArray|ColorArray|MatrixArray)\(\s*(?:\"(_\w+)\"|([\w.]+))")


def script_sets():
    """name -> [(file, line, is it an array)] of every number a script sets on a material (or a property block)."""
    out = {}
    top = os.path.dirname(SH) if os.path.isdir(os.path.join(os.path.dirname(SH), "Scripts")) else os.path.join(ROOT, "Assets", "PSXRacing")
    texts = {}
    for d in ("Scripts", "Editor"):
        for r, _, fs in os.walk(os.path.join(top, d)):
            for f in fs:
                if f.endswith(".cs"):
                    texts[os.path.join(r, f)] = blank(read(os.path.join(r, f)))
    everywhere = {}
    for t in texts.values():
        for v, n in SETID.findall(t):
            everywhere.setdefault(v, set()).add(n)
    for p, t in texts.items():
        mine = {}
        for v, n in SETID.findall(t):
            mine.setdefault(v, set()).add(n)
        for m in SETCALL.finditer(t):
            v = (m.group(4) or "").split(".")[-1]
            for n in ([m.group(3)] if m.group(3) else mine.get(v) or everywhere.get(v) or []):
                out.setdefault(n, []).append((os.path.basename(p), t[:m.start()].count("\n") + 1, m.group(2).endswith("Array")))
    return out


SETGLOBAL = re.compile(r"\bSetGlobal(?:Float|Vector|Color|Int|Integer|Matrix)\(\s*(?:\"(_\w+)\"|([\w.]+))")


def globals_set():
    """The numbers some script sets for the whole world: named in Properties, the material's own would win over them."""
    out = set(); ids = {}
    top = os.path.dirname(SH) if os.path.isdir(os.path.join(os.path.dirname(SH), "Scripts")) else os.path.join(ROOT, "Assets", "PSXRacing")
    texts = [blank(read(os.path.join(r, f))) for d in ("Scripts", "Editor") for r, _, fs in os.walk(os.path.join(top, d)) for f in fs if f.endswith(".cs")]
    for t in texts:
        for v, n in SETID.findall(t):
            ids.setdefault(v, set()).add(n)
    for t in texts:
        mine = {}
        for v, n in SETID.findall(t):
            mine.setdefault(v, set()).add(n)
        for m in SETGLOBAL.finditer(t):
            v = (m.group(2) or "").split(".")[-1]
            out |= {m.group(1)} if m.group(1) else mine.get(v) or ids.get(v) or set()
    return out


def check_rest(say):
    """The shaders with no block, and the scripts that set arrays."""
    bad = 0
    sets = script_sets(); world = globals_set()
    # (the shaders beside the folder too: Resources/LawnBlades, NightSplat, the home computer's)
    more = glob.glob(os.path.join(os.path.dirname(SH), "Resources", "**", "*.shader"), recursive=True)
    for p in sorted(glob.glob(os.path.join(SH, "*.shader"))) + sorted(more):
        fn = os.path.basename(p)
        s = read(p); b = blank(s)
        props, end = properties(b)
        seen = {}
        for m in re.finditer(r"#include\s+\"(PSX\w+\.cginc)\"", b):
            includes(m.group(1), seen)
        code = b[end or 0:] + " ".join(seen.values())
        read_here = set(n for t in [b[end or 0:]] + list(seen.values()) for m in DECL.finditer(t) for n, _ in names(m.group(3)))
        if block_span(s):
            for n in sorted(read_here & set(sets)):
                for f, l, arr in sets[n]:
                    if arr:
                        say("%-28s %s is set as an ARRAY on a material (%s:%d): it does not arrive with the batcher on" % (fn, n, f, l)); bad += 1
            if os.path.dirname(p) != SH:
                say("%-28s has a material block and lies outside the Shaders folder: this tool does not check it" % fn); bad += 1
            elif fn not in WORLD:
                bad += check(fn, say)
            continue
        if fn in SCREEN:
            continue
        named = [n for n in props if props[n] not in TEX and re.search(r"\b" + n + r"\b", re.sub(r"\[\s*\w+\s*\]", " ", code))]
        own = set(n for m in DECL.finditer(b[end or 0:]) for n, _ in names(m.group(3)))      # (its own first, not an include's)
        loose = sorted((n for n in read_here & set(sets) if n not in props and n not in world), key=lambda n: (n not in own, n))
        if not named and loose:
            f, l, _ = sets[loose[0]][0]
            say("%-28s names NO number in Properties, but %s sets %s on its material (line %d): name one of them (never a number that is set for the whole world), e.g. %s" % (fn, f, ", ".join(loose), l, loose[0])); bad += 1
    return bad


def main():
    global SH
    a = sys.argv[1:]
    if len(a) > 1 and a[0] == "--dir":      # another folder of shaders (a merge not checked out)
        SH = a[1]; a = a[2:]
    if a and a[0] == "--fix":
        for fn in (a[1:] or WORLD):
            fix(fn, print)
        a = a[1:]
    bad = 0
    for fn in (a or WORLD):
        bad += check(fn, print)
    if not a:
        bad += check_rest(print)
    print("srpbatch: " + ("every world shader is compatible" if bad == 0 else "%d thing(s) to put right" % bad))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
