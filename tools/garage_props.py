# The pieces of tools/garage-props.ps1 out of the bought package (a tar of <guid>/asset, asset.meta, pathname), each with its own guid.
import gzip, io, os, re, sys, tarfile
from PIL import Image

package, kit = sys.argv[1], sys.argv[2]
NAMES = "Lift Base|LiftBottle|BottleLift|PowerBoxLift|CraneLiftpart|CraneLfitPart|Cart|CartDrawer|CartDrawer01|JerryCan|CardboxBase|CardBox|Wrench|ScrewBox|Vice|LiftBase|CraneLeg|Craneleg|AirCompressor|Hammer"
want = re.compile(r"/(Built-In/Prefabs|Built-In/Material|Mesh|Textures)/(%s)(_(Albedo|Normal|Metallic|AO))?\.(prefab|mat|fbx|png)$" % NAMES)
folder = {"Built-In/Prefabs": "Prefabs", "Built-In/Material": "Materials", "Mesh": "Models", "Textures": "Textures"}

path, held, n = {}, {}, 0


def write(guid):
    global n
    m = want.search(path[guid])
    if not m:
        return
    to = os.path.join(kit, "CarShop", folder[m.group(1)], os.path.basename(path[guid]))
    os.makedirs(os.path.dirname(to), exist_ok=True)
    for kind, data in held.pop(guid, []):
        if kind == "asset.meta":
            open(to + ".meta", "wb").write(data)
            continue
        if to.endswith(".png"):
            im = Image.open(io.BytesIO(data))
            if im.width > 1024:
                im = im.resize((1024, im.height * 1024 // im.width), Image.LANCZOS)
            if os.path.basename(to) == "JerryCan_Albedo.png":   # an American gas can is red
                r, g, b = im.convert("RGB").split()
                im = Image.merge("RGB", (g.point(lambda v: min(255, int(v * 3.6))), r.point(lambda v: int(v * 0.62)), b.point(lambda v: int(v * 0.5))))
            if os.path.basename(to) == "AirCompressor_Albedo.png":   # a maker's name on the tank: the paint beside it is laid over
                w, h = im.size
                patch = im.crop((int(w * 0.46), int(h * 0.66), int(w * 0.54), int(h * 0.78)))
                for i in range(4):
                    im.paste(patch if i % 2 else patch.transpose(Image.FLIP_LEFT_RIGHT), (int(w * 0.46) - (i + 1) * patch.width, int(h * 0.66)))
            im.save(to)
        else:
            open(to, "wb").write(data)
        n += 1


with gzip.open(package, "rb") as z, tarfile.open(fileobj=z, mode="r|") as t:   # (a stream: 4.6 GB, read once)
    for e in t:
        guid, _, kind = e.name.lstrip("./").partition("/")
        if kind == "pathname":
            path[guid] = t.extractfile(e).read().decode("utf8").splitlines()[0].strip()
            write(guid)
        elif kind in ("asset", "asset.meta"):
            held.setdefault(guid, []).append((kind, t.extractfile(e).read()))
            if guid in path:
                write(guid)
        if len(held) > 1:   # (a guid's files lie together: the ones before this one are done with)
            for k in [k for k in held if k != guid]:
                del held[k]
print(n, "files in", kit)
sys.exit(0 if n >= 40 else 1)
