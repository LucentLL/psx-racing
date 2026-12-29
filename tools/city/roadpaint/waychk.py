# waychk.py WAYS PLACENAME:x:z:R .. : traffic lanes and turns near a place against GROUND's outlines (outer curb) and MEDIANS' raised islands: every way whose wheels (0.8 m) cross one
import sys,json,isl,numpy as np; from shapely.geometry import Polygon,LineString,Point; from shapely.ops import unary_union
G='C:/Users/mcgee/PSXWork/batch1/from_ground/outlines9/outlines145.json'; J=json.load(open(G)); IP='C:/Users/mcgee/PSXWork/lanes145/gate/root9/CityPlan/charlotte_islandplan.bytes'
W=list(isl.ways(sys.argv[1]))
RI=[Polygon(r['ring']).buffer(0) for r in json.load(open('C:/Users/mcgee/PSXWork/ground/j145/ringO/islands_oak.json')) if r['kind']!='paint']
for a in sys.argv[2:]:
    nm,x,z,R=a.split(':'); c=Point(float(x),float(z)); R=float(R); O=[Polygon(j['outline']).buffer(0) for j in J]; O=[p for p in O if p.distance(c)<R]; rows=unary_union([LineString([r['left'],r['right']]).buffer(.6) for j in J for r in j['rows'] if Point(r['left']).distance(c)<R+80]) if J else None
    E=unary_union([p.boundary for p in O]).difference(rows); I=[Polygon(v).buffer(0) for k,v in isl.read(IP,float(x),float(z),R+50) if k!=3 and len(v)>2]+[p for p in RI if p.distance(c)<R]; ISL=unary_union(I) if I else Polygon(); n=bad=0
    for t,k,ln,P in W:
        L=LineString(P)
        if L.distance(c)>R: continue
        n+=1; B=L.buffer(.8,cap_style=2); q=B.intersection(E).intersection(c.buffer(R)); i=B.intersection(ISL).intersection(c.buffer(R)); 
        if q.length>.6 or i.area>.3: bad+=1; g=q if q.length>.6 else i; print('  ',t,k,ln,'curb %.1f m, deepest %.2f'%(q.length,.8-L.distance(q) if q.length else 0),'island %.1f m2, middle %.1f m off it'%(i.area,L.distance(ISL)) if i.area>.3 else '','at',[round(v,1) for v in g.centroid.coords[0]])
    print(nm,'ways',n,'over a curb or island',bad)
