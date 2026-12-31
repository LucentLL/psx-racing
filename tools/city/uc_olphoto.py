# uc/olphoto.py OUTLINES.json x,z HALF OUT.jpg : the solved outline (green), its rows (orange) and holes (blue) on the photo; base = uc/mapover.py's first frame if given as 5th
import sys,json; from PIL import Image,ImageDraw
J=json.load(open(sys.argv[1])); cx,cz=map(float,sys.argv[2].split(',')); h=float(sys.argv[3]); i=Image.open(sys.argv[5]).crop((0,0,840,840)).resize((1400,1400)); d=ImageDraw.Draw(i); s=700/h; T=lambda p:((p[0]-cx+h)*s,(cz+h-p[1])*s)
for o in J:
    d.line([T(p) for p in o['outline']+o['outline'][:1]],fill=(0,255,0),width=5)
    for r in o['rows']: d.line([T(r['left']),T(r['right'])],fill=(255,140,0),width=5)
    for q in o['holes']: d.line([T(p) for p in q+q[:1]],fill=(0,255,255),width=3)
i.save(sys.argv[4],quality=88)
