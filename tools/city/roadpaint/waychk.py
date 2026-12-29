# waychk.py WAYS PLACENAME:x:z:R .. : traffic lanes and turns near a place against GROUND's outlines (outer curb) and MEDIANS' raised islands: every way whose wheels (0.8 m) cross one
import sys,json,isl,numpy as np; from shapely.geometry import Polygon,LineString,Point; from shapely.ops import unary_union
import os; G=os.environ.get('OUTJ','C:/Users/mcgee/PSXWork/batch1/from_ground/outlines20/outlines145.json'); J=json.load(open(G)); IP=os.environ.get('IPL','D:/Claude Code/scratch_1224/batch1/root20/CityPlan/charlotte_islandplan.bytes')
W=list(isl.ways(sys.argv[1]))
RI=[Polygon(r['ring']).buffer(0) for r in json.load(open('C:/Users/mcgee/PSXWork/ground/j145/ringO/islands_oak.json')) if r['kind']!='paint']
def gaps(c,R):
    """two street mouths side by side on one line (the two halves of a street with a median): the edge between them is no curb, the median's own curb is in the island plan"""
    o=[]
    for j in J or []:
        r=[(np.array(q['left'],float),np.array(q['right'],float)) for q in j['rows']]
        for a in range(len(r)):
            for b in range(a+1,len(r)):
                P=np.array([*r[a],*r[b]])
                if Point(P.mean(0)).distance(c)>R+80: continue
                d=P[1]-P[0]; d=d/np.hypot(*d); w=np.abs((P-P[0])@np.array([-d[1],d[0]]))
                if w.max()<.8: s=(P-P[0])@d; o.append(LineString([P[s.argmin()],P[s.argmax()]]).buffer(.6))
    return unary_union(o) if o else Polygon()
for a in sys.argv[2:]:
    nm,x,z,R=a.split(':'); c=Point(float(x),float(z)); R=float(R); O=[Polygon(j['outline']).buffer(0) for j in J]; O=[p for p in O if p.distance(c)<R]; rows=unary_union([LineString([r['left'],r['right']]).buffer(.6) for j in J for r in j['rows'] if Point(r['left']).distance(c)<R+80]) if J else None
    gap=gaps(c,R)
    E=unary_union([p.boundary for p in O]).difference(rows).difference(gap); I=[Polygon(v).buffer(0) for k,v in isl.read(IP,float(x),float(z),R+50) if k!=3 and len(v)>2]+[p for p in RI if p.distance(c)<R]; ISL=unary_union(I) if I else Polygon(); n=bad=0
    for t,k,ln,P in W:
        L=LineString(P)
        if L.distance(c)>R: continue
        n+=1; B=L.buffer(.8,cap_style=2); q=B.intersection(E).intersection(c.buffer(R)); i=B.intersection(ISL).intersection(c.buffer(R)); 
        if q.length>.6 or i.area>.3: bad+=1; g=q if q.length>.6 else i; print('  ',t,k,ln,'curb %.1f m, deepest %.2f'%(q.length,.8-L.distance(q) if q.length else 0),'island %.1f m2, middle %.1f m off it'%(i.area,L.distance(ISL)) if i.area>.3 else '','at',[round(v,1) for v in g.centroid.coords[0]])
    print(nm,'ways',n,'over a curb or island',bad)
