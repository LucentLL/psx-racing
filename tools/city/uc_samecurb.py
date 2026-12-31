# uc/samecurb.py OUTLINES.json POINTS.tsv [XKEY ZKEY STEP] : how far the agreed curb points lie from the nearest crossing outline and from the lap profile's right edge (env PROF, ROAD)
import json,csv,sys,os,numpy as np
from shapely.geometry import LineString,Point,Polygon
R=list(csv.DictReader(open(sys.argv[2]),delimiter='\t')); kx=sys.argv[3] if len(sys.argv)>3 else [k for k in R[0] if k.startswith('x_photo')][0]; kz=sys.argv[4] if len(sys.argv)>4 else [k for k in R[0] if k.startswith('z_photo')][0]; st=int(sys.argv[5]) if len(sys.argv)>5 else 1
G=[]
for j in json.load(open(sys.argv[1])):
    o=j['outline']
    try: g=Polygon(o).buffer(0)
    except Exception: g=Polygon(o[0]).buffer(0)
    G.append((j['junction'],g))
P=os.environ.get('PROF'); E=None
if P: q=[r for r in csv.DictReader(open(P),delimiter='\t') if r['road']==os.environ['ROAD']]; E=LineString([(float(r['right_edge_x']),float(r['right_edge_z'])) for r in q])
w=[0,0]
for r in R[::st]:
    p=Point(float(r[kx]),float(r[kz])); d,n=min((g.boundary.distance(p),n) for n,g in G); e=E.distance(p) if E else np.nan; w=[max(w[0],d if d<5 else 0),max(w[1],e)]
    print(r['station_m'],r['piece'],'outline %d %.1f ft'%(n,d/.3048),'| LANES edge %.1f ft'%(e/.3048))
print('worst: outline %.1f ft, LANES %.1f ft'%(w[0]/.3048,w[1]/.3048))
