# OLD | NEW sheets of the snow bench's frames (Editor/SnowPlay.cs), full size, with the near quarter as a crop.
#   py -3 snowhd_sheets.py <Screenshots dir> <out dir> ["caption: tier, size, mode"]
import sys, os, glob
from PIL import Image, ImageDraw, ImageFont
src, out = sys.argv[1], sys.argv[2]
tier = sys.argv[3] if len(sys.argv) > 3 else ""
os.makedirs(out, exist_ok=True)
try: font = ImageFont.truetype("arialbd.ttf", 30)
except Exception: font = ImageFont.load_default()
made = []
for o in sorted(glob.glob(os.path.join(src, "snowhd_*_OLD.png"))):
    n = o[:-8] + "_NEW.png"
    if not os.path.exists(n): continue
    a, b = Image.open(o).convert("RGB"), Image.open(n).convert("RGB")
    w, h = a.size
    base = os.path.basename(o)[7:-8]
    s = Image.new("RGB", (w * 2 + 8, h + 44), (0, 0, 0))
    s.paste(a, (0, 44)); s.paste(b, (w + 8, 44))
    d = ImageDraw.Draw(s)
    d.text((10, 6), "OLD  " + base, fill=(255, 255, 0), font=font)
    d.text((w + 18, 6), "NEW  " + base + ("   |  " + tier if tier else ""), fill=(255, 255, 0), font=font)
    p = os.path.join(out, "OLD_NEW_" + base + ".jpg")
    s.save(p, quality=90); made.append(p)
    ca, cb = a.crop((w // 2, h // 2, w, h)), b.crop((w // 2, h // 2, w, h))
    c = Image.new("RGB", (ca.width * 2 + 8, ca.height)); c.paste(ca, (0, 0)); c.paste(cb, (ca.width + 8, 0))
    c.save(os.path.join(out, "CROP_" + base + ".jpg"), quality=92)
    b.save(os.path.join(out, "NEW_" + base + ".jpg"), quality=93)   # the new picture alone, full size
print(len(made), "sheets in", out)
