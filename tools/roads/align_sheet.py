# align_sheet.py - one sheet per stage: the whole stage with the roads that join it, and its three worst places enlarged
# (map line white, old game line red, new line green, side roads blue / orange) with the steering along each.
#   py align_sheet.py <lines dir> <out dir> <report.txt> [pre,pre]
import os, re, subprocess, sys
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__)); L, out, rep = sys.argv[1:4]
pres = sys.argv[4].split(',') if len(sys.argv) > 4 else 'brock swiss swa gap mtm beech chimney brp'.split()
R = {}
for l in open(rep, encoding='utf8'):
    m = re.match(r'(\w+)\s+(old|new)\s+([\d.]+) km\s+reversals\s+(\d+)\s+FALSE\s+(\d+).*?quick corners\s+(\d+)\s+curv\. change\s+(\d+)/km.*?middle p95 ([\d.]+) max ([\d.]+)', l)
    if m: R[m[1], m[2]] = m.groups()[2:]
f = ImageFont.truetype('arialbd.ttf', 30)
for p in pres:
    a, b = os.path.join(out, f'_o_{p}.png'), os.path.join(out, f'_w_{p}.png')
    subprocess.run([sys.executable, os.path.join(here, 'align_overview.py'), p, a], check=True); subprocess.run([sys.executable, os.path.join(here, 'align_plots.py'), L, p, b, '--size', '180'], check=True)
    A, B = Image.open(a), Image.open(b); w = B.width; A = A.resize((w, A.height * w // A.width)) if A.width / A.height > 1.25 else A.resize((1500 * A.width // A.height, 1500))
    S = Image.new('RGB', (w, A.height + B.height + 118), (18, 18, 20)); S.paste(A, ((w - A.width) // 2, 0)); S.paste(B, (0, A.height + 112)); d = ImageDraw.Draw(S); o, n = R[p, 'old'], R[p, 'new']
    d.text((12, A.height + 8), f'FALSE REVERSALS {o[2]} | {n[2]}    quick corners {o[3]} | {n[3]}    steering change per km {o[4]} | {n[4]}    length {o[0]} | {n[0]} km    from the pavement middle at most {o[6]} | {n[6]} m   (OLD | NEW)', font=f, fill=(255, 230, 120))
    d.text((12, A.height + 58), 'The three worst places: white = the map, RED = the game until now, GREEN = new, blue = roads that join; grey ground = 1 m lidar (light = level)', font=f, fill=(230, 230, 230))
    S.save(os.path.join(out, f'PLAN_{p}.png')); os.remove(a); os.remove(b); print(p, S.size)
