# uc/_lotat.py DATA s,y ... : every lot, trim or way of the lot plan and the map over a point
import sys,struct,numpy as np,shapely; sys.path[:0]=['uc','.','D:/Claude Code/wt/ground/tools/city']; import lots9 as L,ow,survey_lots as SL; from shapely.geometry import Polygon,Point
D=sys.argv[1]; h,P,rest=L.read(open(D+'/CityPlan/charlotte_lotplan.bytes','rb').read()); osm=SL.read_lots(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes')
print('header',h if not isinstance(h,bytes) else h[:20],len(P),'lots',len(rest)); n0,=struct.unpack_from('<i',rest,0); sz=struct.calcsize('<iifbffffB'); W=[struct.unpack_from('<iifbffffB',rest,4+sz*i) for i in range(n0)]; p=4+n0*sz; nt,=struct.unpack_from('<i',rest,p); p+=4; tr={}
for _ in range(nt):
    li,m=struct.unpack_from('<iH',rest,p); p+=6; G=[]
    for _ in range(m):
        nr,=struct.unpack_from('<H',rest,p); p+=2; rr=[]
        for _ in range(nr): c,=struct.unpack_from('<H',rest,p); rr.append(np.frombuffer(rest,'<f4',2*c,p+2).reshape(-1,2)); p+=2+8*c
        G.append(Polygon(rr[0],[q for q in rr[1:] if len(q)>2]))
    tr[li]=shapely.make_valid(shapely.MultiPolygon(G)) if G else Polygon()
for a in sys.argv[2:]:
    s,y=map(float,a.split(',')); q=Point(*ow.xy((s,y))[0]); print(a,q)
    for i,(k,r,t) in enumerate(P):
        g=shapely.make_valid(Polygon(r[0],[u for u in r[1:] if len(u)>2])); d=g.distance(q)
        if d<3: print('   new lot',i,k,'area %.0f'%g.area,'dist %.1f'%d,'holes',len(r)-1,str(t)[:80])
    for i,g in enumerate(osm):
        if g is None: continue
        d=g.distance(q); 
        if d<3: print('   map lot',i,'area %.0f'%g.area,'dist %.1f'%d,'trim',('%.0f m2, %.1f away'%(tr[i].area,tr[i].distance(q)) if i in tr and not tr[i].is_empty else 'empty' if i in tr else 'none'))
    for w in W:
        if max(abs(w[4]-q.x),abs(w[5]-q.y))<14: print('   way',w)
