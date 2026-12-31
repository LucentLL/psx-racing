# uc/laysee.py DATA LOG.json OUT.jpg COLS PX : the laid streets on the photo: new street's edges white, its line magenta, other streets orange, survey outline cyan
import sys,os,json,numpy as np,shapely; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground',r'D:\Claude Code\wt\ground\tools\city']
from photo_to_city import city_to_photo; import ph,county_pavement as cp,streetfile as F; from PIL import Image,ImageDraw,ImageFont; from shapely.geometry import LineString
k=F.Kit(sys.argv[1]); L=[v for v in json.load(open(sys.argv[2])) if 'piece' in v]; C,PX=int(sys.argv[4]),int(sys.argv[5]); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); LN=[LineString(p) for p in k.P]; T=shapely.STRtree(LN); W=Image.new('RGB',(C*PX,-(-len(L)//C)*PX)); f=ImageFont.truetype('arialbd.ttf',16); new={v[q] for v in L for q in('piece','link') if q in v}|{x for v in L for x in v.get('twin',[])}
for n,v in enumerate(L):
    P=np.vstack([k.P[v['piece']]]+[k.P[x] for x in v.get('twin',[])]); c=(P.min(0)+P.max(0))/2; h=max(40,(P.max(0)-P.min(0)).max()/2+25); im=Image.new('RGB',(PX-3,PX-3),(30,30,30)); q=4
    for a in range(q):
        for b in range(q):
            hh=h/q; x,z=c[0]-h+hh*(2*a+1),c[1]+h-hh*(2*b+1)
            try: t_,_=ph.crop(*city_to_photo(x,z),hh,(PX-3)//q+1); im.paste(t_.convert('RGB'),(a*(PX-3)//q,b*(PX-3)//q))
            except Exception: pass
    d=ImageDraw.Draw(im); m=(PX-3)/2/h; t=lambda p:((p[0]-c[0]+h)*m,(c[1]+h-p[1])*m); B=shapely.box(c[0]-h,c[1]-h,c[0]+h,c[1]+h)
    for a,nm,g in G.query(*B.bounds):
        if a!='Edge-of-Pavement': continue
        g=shapely.make_valid(g)
        for y in getattr(g,'geoms',[g]):
            if y.geom_type=='Polygon':
                for r in [y.exterior,*y.interiors]: d.line([t(p) for p in r.coords],fill=(0,230,230),width=1)
    for i in T.query(B):
        i=int(i); d.line([t(p) for p in k.P[i]],fill=(255,60,255) if i in new else (255,150,0),width=2)
        if i in new:
            hd,kn=k.lrec(k.lane['laneplan_read'][0][i],k.L(i)); S,A=kn; s=np.linspace(0,k.L(i),60); X=F.at(k.P[i],s).T; u=F.at(k.P[i],np.minimum(s+1,k.L(i))).T-F.at(k.P[i],np.maximum(s-1,0)).T; u/=np.hypot(*u.T)[:,None]; nl=np.c_[-u[:,1],u[:,0]]
            for j,sg in((0,1),(1,-1)): d.line([t(p) for p in X+nl*(sg*np.interp(s,S,A[:,j])/100)[:,None]],fill=(255,255,255),width=2)
    d.rectangle((0,0,PX,20),fill=(0,0,0)); d.text((3,1),'%s %s  %.0f m  w %s'%(v['order'],v['name'],v['length'],v['width']),fill=(255,255,0),font=f); W.paste(im,(PX*(n%C),PX*(n//C)))
W.save(sys.argv[3],quality=87); print(len(L),W.size)
