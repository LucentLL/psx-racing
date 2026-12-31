# uc/missingside.py DATA OUT.tsv : streets of the county survey that join a street of the game's file and are not in the file. The survey has public right of way only (no private roads, no lots).
# pavement minus the file's streets with their width; what is left, wider than 10 ft, and runs farther than 100 ft from every street of the file = a missing street; every place where it touches a street of the file = one missing mouth
import sys,time,collections,numpy as np,shapely; sys.path.insert(0,r'D:\Claude Code\wt\ground\tools\city'); import county_pavement as cp
from shapely.geometry import LineString,Point,box; from shapely.ops import unary_union
D,OUT=sys.argv[1:3]; G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); N,ctl,E,NE=cp.read_map(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'); t0=time.time()
LN=[LineString(e['pts']) if len(e['pts'])>1 else Point(e['pts'][0]) for e in E]; T=shapely.STRtree(LN); H=[(26 if e['cls']==5 else 11 if e['link'] else min(17,max(8.5,e['width']/2+4.5))) for e in E]; BF=[l.buffer(h,cap_style='round',quad_segs=4) for l,h in zip(LN,H)]
P=np.concatenate([np.asarray(e['pts'],float) for e in E]); x0,z0=P.min(0); x1,z1=P.max(0); BX=list(map(float,sys.argv[3].split(','))) if len(sys.argv)>3 else None; (x0,z0,x1,z1)=BX or (x0,z0,x1,z1); W=512; M=170; out=[]; miles=0.; seen=[]; nt=0
import os,pickle; CK=OUT+".part"; dn=-9e9
if os.path.exists(CK): dn,out,miles,nt=pickle.load(open(CK,"rb"))   # goes on where it was stopped
for ax in np.arange(x0,x1,W):
    if ax<=dn: continue
    for az in np.arange(z0,z1,W):
        B=box(ax-M,az-M,ax+W+M,az+W+M); C=box(ax,az,ax+W,az+W); near=T.query(B)
        if not len(near): continue
        g=[(n,q if q.is_valid else shapely.make_valid(q)) for a,n,q in G.query(ax-M,az-M,ax+W+M,az+W+M) if a=='Edge-of-Pavement']
        if not g: continue
        nt+=1; st=unary_union([BF[i] for i in near]); r=unary_union([q.intersection(B) for _,q in g]).difference(st).buffer(-1.5).buffer(1.5); lines=shapely.union_all([LN[i] for i in near])
        for y in getattr(r,'geoms',[r]):
            if y.is_empty or y.area<150: continue
            c=shapely.get_coordinates(y.exterior.segmentize(8)) if y.geom_type=='Polygon' else shapely.get_coordinates(y); d=shapely.distance(shapely.points(c),lines); reach=float(d.max())
            if reach<30: continue
            q=y.intersection(C)
            if not q.is_empty: miles+=q.area/max(4.,2*y.area/y.length)/1609.34
            k=y.buffer(1.2).intersection(st)
            for v in getattr(k,'geoms',[k]):
                if v.is_empty or v.area<3: continue
                p=v.representative_point()
                if not C.contains(p) or v.length/2>60: continue
                i=int(near[np.argmin([LN[j].distance(p)-H[j] for j in near])]); nm=collections.Counter()
                for n,s in g:
                    if s.intersects(y): nm[n or '']+=s.intersection(y).area
                out.append((E[i]['cls'],E[i]['name'] or '',i,p.x,p.y,v.length/2,2*y.area/y.length,reach,nm.most_common(1)[0][0] if nm else ''))
    pickle.dump((ax,out,miles,nt),open(CK,"wb"))
if os.path.exists(CK): os.remove(CK)
out.sort(key=lambda o:(-o[0],o[1])); open(OUT,'w',encoding='utf-8').write('class\tstreet\tpiece\tx\tz\tmouth_m\twidth_m\treach_m\tname_in_survey\n'+''.join('%d\t%s\t%d\t%.0f\t%.0f\t%.0f\t%.1f\t%.0f\t%s\n'%o for o in out)); print(nt,'windows; missing mouths',len(out),'by class of the street they join',dict(collections.Counter(o[0] for o in out)),'| about %.0f mi of missing street'%miles,'| %.0f s'%(time.time()-t0))
