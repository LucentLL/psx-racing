# uc/laycross.py DATA OUTLINES.bytes OUT.jpg COLS PX HALF [node,..] : outlines on the photo (ring white, rows of the arms yellow, streets orange)
import sys,os,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground',r'D:\Claude Code\wt\ground\tools\city']
from photo_to_city import city_to_photo; import ph,streetfile as F,olblock as O,shapely; from PIL import Image,ImageDraw,ImageFont; from shapely.geometry import LineString
k=F.Kit(sys.argv[1]); B=O.read(sys.argv[2])[1]; C,PX,h=int(sys.argv[4]),int(sys.argv[5]),float(sys.argv[6]); want=set(map(int,sys.argv[7].split(','))) if len(sys.argv)>7 else None; B=[b for b in B if not want or want&(set(b['members'])|{b['own']})]; T=shapely.STRtree([LineString(p) for p in k.P]); W=Image.new('RGB',(C*PX,-(-len(B)//C)*PX)); f=ImageFont.truetype('arialbd.ttf',16)
for n,b in enumerate(B):
    R=np.array(b['ring']); c=(R.min(0)+R.max(0))/2; im=Image.new('RGB',(PX-3,PX-3),(40,40,40)); q=3
    for a in range(q):
        for e in range(q):
            hh=h/q; x,z=c[0]-h+hh*(2*a+1),c[1]+h-hh*(2*e+1)
            try: t_,_=ph.crop(*city_to_photo(x,z),hh,(PX-3)//q+1); im.paste(t_.convert('RGB'),(a*(PX-3)//q,e*(PX-3)//q))
            except Exception: pass
    d=ImageDraw.Draw(im); m=(PX-3)/2/h; t=lambda p:((p[0]-c[0]+h)*m,(c[1]+h-p[1])*m)
    for i in T.query(shapely.box(c[0]-h,c[1]-h,c[0]+h,c[1]+h)): d.line([t(p) for p in k.P[int(i)]],fill=(255,150,0),width=1)
    d.line([t(p) for p in b['ring']+b['ring'][:1]],fill=(255,255,255),width=2)
    for a in b['arms']: d.line([t(a[3]),t(a[4])],fill=(255,255,0),width=2)
    d.rectangle((0,0,PX,20),fill=(0,0,0)); d.text((3,1),'%s  %s'%('+'.join(map(str,b['members'])) or b['own'],' x '.join(sorted({k.names[k.E[a[0]][2]] for a in b['arms']}))),fill=(255,255,0),font=f); W.paste(im,(PX*(n%C),PX*(n//C)))
W.save(sys.argv[3],quality=88); print(len(B),W.size)
