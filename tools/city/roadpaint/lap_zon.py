# which traced places still lie on a profile's road
import sys,struct; sys.path[:0]=['.']; F=sys.argv[1]; sys.argv=['x']
import numpy as np,csv; from shapely.geometry import Polygon,Point; from shapely.ops import unary_union
b=open(F,'rb').read(); o=8; G=[]
n,=struct.unpack_from('<i',b,o); o+=4
for i in range(n): k=b[o]; G.append(np.frombuffer(b,'<f4',2*k,o+2).reshape(-1,2).astype(float)); o+=2+8*k+24
U=unary_union([Polygon(p).convex_hull.buffer(.05) for p in G if len(p)>2]); U=list(U.geoms); C={}
for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/uc_profile3/profile_c7.tsv'),delimiter='\t'):
    if not r['left_edge_x'] or not r['right_edge_x']: continue
    p=Point((float(r['left_edge_x'])+float(r['right_edge_x']))/2,(float(r['left_edge_z'])+float(r['right_edge_z']))/2)
    for i,u in enumerate(U):
        if u.contains(p): C.setdefault(i,{}).setdefault(r['road']+' '+r['piece'],[]).append(float(r['station_m']))
print(n,'zones,',len(U),'places'); [print(i,'%.0f m2'%U[i].area,tuple(round(v) for v in U[i].centroid.coords[0]),{k:(min(v),max(v)) for k,v in q.items()}) for i,q in C.items()]
