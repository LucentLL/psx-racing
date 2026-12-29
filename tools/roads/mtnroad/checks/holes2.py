import sys,json,numpy as np,shapely
d=json.load(open(sys.argv[1])); T=[]
for p in d['parts']:
    if p['m'] in('white','yellow'): continue
    v=np.array(p['v'],float).reshape(-1,3)[:,[0,2]]; T.append(v[np.array(p['t']).reshape(-1,3)])
T=np.concatenate(T); a=shapely.polygons(T); a=a[shapely.area(a)>1e-7]; U=shapely.union_all(shapely.make_valid(a)).buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2); wp=np.load(__import__('os').environ.get('MTN_WP','waypoints.npy') if 1 else 'waypoints.npy')[:,[0,2]]; o=[]
for g in getattr(U,'geoms',[U]):
    for r in g.interiors:
        P=shapely.Polygon(r)
        if P.area>.002: c=np.array(P.centroid.coords[0]); i=np.hypot(*(wp-c).T).argmin(); o.append((P.area,4*i,round(float(np.hypot(*(wp[i]-c))),1)))
o.sort(reverse=True); print('pieces',[round(g.area) for g in getattr(U,'geoms',[U])][:8],'holes',len(o),'sum %.2f m2'%sum(x[0] for x in o)); print([(round(a,3),b,c) for a,b,c in o[:30]])
