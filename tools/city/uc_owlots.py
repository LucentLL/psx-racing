# uc/owlots.py DATA IN_LOTPLAN OUT_LOTPLAN own x0,z0,x1,z1 : the county's paved lots beside a road laid as one surface, joined to its driveway mouths (survey_lots.py lays only lots on streets of class 0 to 3; the big roads' lots are all missing)
import sys,struct,json,numpy as np,shapely,importlib.util as iu; sys.path[:0]=['uc','.','D:/Claude Code/wt/ground/tools/city']; import lots9 as L,olblock as O,survey_lots as SL; from shapely.geometry import Polygon,LineString,box; from shapely.ops import unary_union
D,I,Q,own=sys.argv[1:4]+[int(sys.argv[4])]; bx=[float(v) for v in sys.argv[5].split(',')]; pl=lambda g:[p for p in getattr(g,'geoms',[g]) if p.geom_type=='Polygon']
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/pc152/trace/survey.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV)
h,P,rest=L.read(open(I,'rb').read()); x=[b for b in O.read(D+'/CityPlan/charlotte_outlines.bytes')[1] if b['own']==own][0]; R=np.array(x['ring'],float); S=Polygon(R).buffer(0); road=S.buffer(-6.5).buffer(6.5); ends=unary_union([LineString([R[i],R[(i+1)%len(R)]]) for i in range(len(R)) if x['flag'][i]])
near=lambda k,R0:R0[:,0].max()>bx[0]-60 and R0[:,0].min()<bx[2]+60 and R0[:,1].max()>bx[1]-60 and R0[:,1].min()<bx[3]+60
have=[shapely.make_valid(Polygon(r[0],[q for q in r[1:] if len(q)>2])) for k,r,t in P if near(k,r[0])]
osm=SL.read_lots(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'); n0,=struct.unpack_from('<i',rest,0); p=4+n0*struct.calcsize('<iifbffffB'); nt,=struct.unpack_from('<i',rest,p); p+=4; tr={}
for _ in range(nt):
    li,m=struct.unpack_from('<iH',rest,p); p+=6; G=[]
    for _ in range(m):
        nr,=struct.unpack_from('<H',rest,p); p+=2; rr=[]
        for _ in range(nr): c,=struct.unpack_from('<H',rest,p); rr.append(np.frombuffer(rest,'<f4',2*c,p+2).reshape(-1,2)); p+=2+8*c
        G.append(Polygon(rr[0],[q for q in rr[1:] if len(q)>2]))
    tr[li]=unary_union(G)
print(nt,"trims"); mine=[tr.get(i,g) for i,g in enumerate(osm) if g is not None and g.intersects(box(*bx))]; H=unary_union([g.buffer(0) for g in have+mine]); print(len(have),'lots there from the survey,',len(mine),'of the map')
sv=[(g,t) for g,t in SV.load('C:/Users/mcgee/PSXWork/dd/county_impervious_2026-12-20/commercial/unzipped/Impervious_Commercial.gpkg','Impervious_Commercial',*bx,('subtheme',))]; bld=unary_union([g for g,t in sv if t=='Building']); add=[]
wayin=ends.buffer(7,cap_style='flat')
for g in [q for g,t in sv if t=='Paved' for q in SL.clean(g,SL.KIND_COM)]:
    ov=g.intersection(H).area/g.area
    if ov>.3 : A=g; g=g.difference(H.buffer(.05)); g=unary_union([q for q in pl(g) if q.distance(ends)<1. and q.area>2]); print('  lot already there: only what is missing at a mouth, %.0f m2'%g.area)
    if g.is_empty: continue
    # the grass and walk between lot and curb, but asphalt right up to every mouth
    j=unary_union([g,S]).buffer(4,join_style='mitre').buffer(-4,join_style='mitre').intersection(wayin); q=unary_union([g.difference(road.buffer(4.2)),g.intersection(wayin),j]).difference(S.buffer(.02)).difference(H.buffer(.02)); add+=[z for z in SL.clean(q.buffer(.02),SL.KIND_COM) if z.area>4]
if H.distance(ends)<8:   # a lot of the map's own that stops short of its mouth
    j=unary_union([H.intersection(ends.buffer(25)),S]).buffer(4,join_style='mitre').buffer(-4,join_style='mitre').intersection(ends.buffer(7,cap_style='flat')).difference(S.buffer(.02)).difference(unary_union([H]+add).buffer(.02)); add+=[z for z in pl(j) if z.area>4 and z.distance(H)<.2]
add=[max(pl(a.difference(unary_union(add[:i]).buffer(.02))),key=lambda q:q.area) if i else a for i,a in enumerate(add)]
for a in add: a=shapely.geometry.polygon.orient(a.simplify(.1),1.); P.append((1,[np.array(r.coords)[:-1] for r in [a.exterior]+[q for q in a.interiors if Polygon(q).area>3]],b'\0')); print('  new %.0f m2 at (%.0f,%.0f), to the mouths %.2f m'%(a.area,a.centroid.x,a.centroid.y,a.distance(ends)))
open(Q,'wb').write(L.write(h,P,rest)); print(len(add),'added,',len(P),'polygons')
