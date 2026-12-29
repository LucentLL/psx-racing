# parkchk.py WAYS CURBPARK.bytes : no lane and no turn of the traffic through a parked car (car 1.8 m wide, driven 1.9 m), and no lane whose middle runs inside a parking strip
import sys,struct,isl,numpy as np; from shapely.geometry import Polygon,LineString; from shapely.strtree import STRtree
b=open(sys.argv[2],'rb').read(); p=12; S=[];K=[]
for _ in range(struct.unpack_from('<i',b,8)[0]): n0,n=struct.unpack_from('<ii',b,p); p+=8; S.append(Polygon(np.frombuffer(b,'<f4',2*n,p).reshape(-1,2))); p+=8*n
n,=struct.unpack_from('<i',b,p); p+=4
for _ in range(n):
    x,z,y=struct.unpack_from('<fff',b,p); p+=13; f=np.array([np.sin(np.radians(y)),np.cos(np.radians(y))]); r=np.array([f[1],-f[0]]); c=np.array([x,z]); K.append(Polygon([c+a*f*2.35+q*r*.9 for a,q in ((1,1),(1,-1),(-1,-1),(-1,1))]))
T=STRtree(K); U=STRtree(S); hit=ins=0; near=9; nw=0
for t,k,ln,P in isl.ways(sys.argv[1]):
    if len(P)<2: continue
    L=LineString(P); nw+=1; B=L.buffer(.95,cap_style=2)
    for i in T.query(B):
        a=B.intersection(K[i]).area
        if a>.02: hit+=1; print(t,k,ln,'through the parked car at %.1f,%.1f'%tuple(np.array(K[i].centroid.coords[0])),'%.1f m2'%a)
    for i in T.query(L.buffer(4)): near=min(near,L.distance(K[i])-.95)
    if t=='L':
        for i in U.query(L):
            q=L.intersection(S[i]).length
            if q>1.5: ins+=1; print(t,k,'%.0f m in a parking strip at'%q,[round(v,1) for v in L.intersection(S[i]).centroid.coords[0]])
print('ways',nw,'strips',len(S),'cars',n,'| through a parked car',hit,'| lanes in a strip',ins,'| nearest %.2f m'%near)
