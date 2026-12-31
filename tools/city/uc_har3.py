# uc/har3.py x,z HALF OUT.jpg [extra.json] : streets of a data folder (DATA=) with numbers, MEDIANS' island and own lines on the photo
import sys,os,json,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import ph,streetfile as F; from PIL import Image,ImageDraw,ImageFont
x,z=map(float,sys.argv[1].split(',')); H=float(sys.argv[2]); Z=1400; im,_=ph.crop(*city_to_photo(x,z),H,Z); im=im.convert('RGB'); d=ImageDraw.Draw(im); T=lambda p:((p[0]-x+H)*Z/2/H,(z+H-p[1])*Z/2/H); f=ImageFont.truetype('arial.ttf',26)
k=F.Kit(os.environ.get('DATA','D:/Claude Code/scratch_1224/ground/t145/data100'))
for e,P in enumerate(k.P):
    if np.abs(P-(x,z)).max(1).min()<H*1.2:
        d.line([T(p) for p in P],fill=(255,60,255) if e<25626 else (60,255,60),width=3); q=[p for p in P if np.abs(p-(x,z)).max()<H*.92]
        if q: d.text(T(q[len(q)//2]),str(e),fill=(255,255,0),font=f)
        for p in(P[0],P[-1]): u,v=T(p); d.ellipse((u-6,v-6,u+6,v+6),outline=(255,60,255),width=3)
for a in sys.argv[4:]:
    for c,L in json.load(open(a)): d.line([T(p) for p in L],fill=tuple(c),width=3)
im.save(sys.argv[3],quality=88)
