import sys, os, glob
from PIL import Image, ImageDraw, ImageFont
src, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
try: font = ImageFont.truetype("arialbd.ttf", 34)
except Exception: font = ImageFont.load_default()
olds = sorted(glob.glob(os.path.join(src, "snowhd_*_OLD.png")))
made = []
for o in olds:
    n = o[:-8] + "_NEW.png"
    if not os.path.exists(n): continue
    a, b = Image.open(o).convert("RGB"), Image.open(n).convert("RGB")
    w, h = a.size
    s = Image.new("RGB", (w * 2 + 8, h), (0, 0, 0))
    s.paste(a, (0, 0)); s.paste(b, (w + 8, 0))
    d = ImageDraw.Draw(s)
    base = os.path.basename(o)[7:-8]
    for x, t in ((0, "OLD (128 px turf)"), (w + 8, "NEW (pack snow HD)")):
        d.rectangle((x + 10, 10, x + 10 + 560, 56), fill=(0, 0, 0))
        d.text((x + 18, 14), t + "  " + base, fill=(255, 255, 0), font=font)
    p = os.path.join(out, "OLD_NEW_" + base + ".jpg")
    s.save(p, quality=90); made.append(p)
    # crops: the near verge, full resolution, lower-right quarter of each
    ca = a.crop((w // 2, h // 2, w, h)); cb = b.crop((w // 2, h // 2, w, h))
    c = Image.new("RGB", (ca.width * 2 + 8, ca.height)); c.paste(ca, (0, 0)); c.paste(cb, (ca.width + 8, 0))
    c.save(os.path.join(out, "CROP_" + base + ".jpg"), quality=92)
print("\n".join(made))
