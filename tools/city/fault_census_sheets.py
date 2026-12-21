# ROADS-1220: the fixed sample's OLD | NEW sheets (Editor/CityRefSpots.FaultCensus.cs RunFaultShots writes the frames).
#
#   py tools\city\fault_census_sheets.py <shots dir> <sample.tsv> <out dir> [<census dir> <OLD tag> <NEW tag>] [--look "text"]
#
# One sheet a place: the driver's eye OLD | NEW, a zoomed crop of each (the middle of the frame), the plan from above
# OLD | NEW, and the place's census row OLD -> NEW. Frames: <id>_old_eye.png, <id>_new_eye.png, <id>_old_top.png,
# <id>_new_top.png (and <id>_old_night_eye.png / <id>_new_night_eye.png where shot: a second sheet <id>_night.jpg).
import sys, os, csv
from PIL import Image, ImageDraw, ImageFont

W, H = 960, 540


def font(size):
    for name in ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except Exception:
            pass
    return ImageFont.load_default()


def load(path):
    if not os.path.exists(path):
        im = Image.new("RGB", (W, H), (40, 40, 40))
        ImageDraw.Draw(im).text((20, 20), "missing: " + os.path.basename(path), fill=(255, 120, 120), font=font(20))
        return im
    return Image.open(path).convert("RGB")


def crop_zoom(im, fx=0.5, fy=0.62, frac=0.34):
    w, h = im.size
    cw, ch = int(w * frac), int(h * frac)
    x0 = max(0, min(w - cw, int(w * fx - cw / 2)))
    y0 = max(0, min(h - ch, int(h * fy - ch / 2)))
    return im.crop((x0, y0, x0 + cw, y0 + ch)).resize((W, H), Image.LANCZOS)


def census(d, tag):
    rows = {}
    if not d:
        return rows
    import glob
    for f in sorted(glob.glob(os.path.join(d, "fc_%s.tsv" % tag)) + glob.glob(os.path.join(d, "fc_%s_p*.tsv" % tag))):
        with open(f, encoding="utf-8") as fh:
            for r in csv.DictReader(fh, delimiter="\t"):
                rows[r["id"]] = r
    return rows


def row_text(r):
    if r is None:
        return "no census row"
    g = lambda k: r.get(k, "") or "-"
    return "gap %s m, overlap %s m2, step %s m, paint/paint %s+%s+%s, ends %s, dashes %s/%s/%s, surface %s m, grain %s m, raised %s m2, seam %s m, ghost %s m" % (
        g("a_gap_m"), g("b_over_m2"), g("b_step_m"), g("c1_stack_m"), g("c2_wy"), g("c3_close"), g("d_ends"), g("e1_cycle"), g("e2_cut"), g("e3_double"),
        g("f1_surf_m"), g("f2_grain_m"), g("g_raised_m2"), g("h_seam_m"), g("i_bleed_m"))


NEWLABEL = "PSX_CITY_ONEPAVE=1"   # (ROADS-2) --newlabel names the switch the NEW frames were shot with


def sheet(shots, pid, kind, x, z, out, old_row, new_row, look, night=False):
    sfx = "_night" if night else ""
    eo = load(os.path.join(shots, "%s_old%s_eye.png" % (pid, sfx)))
    en = load(os.path.join(shots, "%s_new%s_eye.png" % (pid, sfx)))
    cells = [eo.resize((W, H), Image.LANCZOS), en.resize((W, H), Image.LANCZOS), crop_zoom(eo), crop_zoom(en)]
    labels = ["OLD, driver's eye", "NEW (" + NEWLABEL + "), driver's eye", "OLD, zoomed", "NEW, zoomed"]
    if not night:
        to = load(os.path.join(shots, "%s_old_top.png" % pid))
        tn = load(os.path.join(shots, "%s_new_top.png" % pid))
        cells += [to.resize((W, H), Image.LANCZOS), tn.resize((W, H), Image.LANCZOS)]
        labels += ["OLD, from above (north up)", "NEW, from above"]
    rows = len(cells) // 2
    head = 118
    im = Image.new("RGB", (2 * W, head + rows * H), (18, 18, 18))
    d = ImageDraw.Draw(im)
    f1, f2, f3 = font(26), font(17), font(15)
    d.text((14, 8), "%s  %s  (%s, %s)   EDITOR, %s, edit mode, tiles built live" % (pid, kind, x, z, "night" if night else "noon"), fill=(255, 255, 255), font=f1)
    d.text((14, 44), "LOOK FOR: " + look, fill=(255, 220, 120), font=f2)
    d.text((14, 70), "census OLD: " + row_text(old_row), fill=(200, 200, 200), font=f3)
    d.text((14, 92), "census NEW: " + row_text(new_row), fill=(170, 230, 170), font=f3)
    for i, c in enumerate(cells):
        px, py = (i % 2) * W, head + (i // 2) * H
        im.paste(c, (px, py))
        d.rectangle((px + 8, py + 8, px + 8 + 11 * len(labels[i]), py + 34), fill=(0, 0, 0))
        d.text((px + 14, py + 11), labels[i], fill=(255, 255, 255), font=f2)
    os.makedirs(out, exist_ok=True)
    path = os.path.join(out, "%s%s.jpg" % (pid, sfx))
    im.save(path, quality=88)
    return path


def main():
    a = sys.argv[1:]
    global NEWLABEL
    if "--newlabel" in a:
        i = a.index("--newlabel")
        NEWLABEL = a[i + 1]
        del a[i:i + 2]
    look = "the grain of the asphalt across every join (road to road, road to junction slab), thin pale lines beside and between dashes, line ends, gaps, steps"
    if "--look" in a:
        i = a.index("--look")
        look = a[i + 1]
        del a[i:i + 2]
    shots, sample, out = a[0], a[1], a[2]
    old = census(a[3], a[4]) if len(a) > 5 else {}
    new = census(a[3], a[5]) if len(a) > 5 else {}
    with open(sample, encoding="utf-8") as fh:
        for r in csv.DictReader(fh, delimiter="\t"):
            pid = r["id"]
            p = sheet(shots, pid, r["kind"], r["x"], r["z"], out, old.get(pid), new.get(pid), look)
            print(p)
            if os.path.exists(os.path.join(shots, "%s_new_night_eye.png" % pid)) or os.path.exists(os.path.join(shots, "%s_old_night_eye.png" % pid)):
                print(sheet(shots, pid, r["kind"], r["x"], r["z"], out, old.get(pid), new.get(pid), look, night=True))


if __name__ == "__main__":
    main()
