# uc/ppat.py DATA x,z .. : zones and shapes of the paint plan over or near (6 m) a point
import sys,struct,numpy as np
from shapely.geometry import Polygon,Point
b=open(sys.argv[1]+'/Assets/PSXRacing/Resources/charlotte_paintplan.bytes','rb').read(); assert struct.unpack_from('<Ii',b)==(0x4E4C5050,1); o=8; Z=[]
for q in range(2):
    n,=struct.unpack_from('<i',b,o); o+=4; L=[]
    for i in range(n): k,y=b[o],b[o+1]; L.append((np.frombuffer(b,'<f4',2*k,o+2).reshape(k,2),y)); o+=26+8*k
    Z.append(L)
print(len(Z[0]),'zones',len(Z[1]),'shapes')
for a in sys.argv[2:]:
    p=Point(*map(float,a.split(','))); r=[(i,q) for i,(q,y) in enumerate(Z[0]) if len(q)>2 and Polygon(q).buffer(0).contains(p)]
    print(a,'zones',[(i,q.round(1).tolist()) for i,q in r],'shapes within 6 m',[(i,'yellow' if y else 'white',q.mean(0).round(1).tolist(),round(Polygon(q).area,1)) for i,(q,y) in enumerate(Z[1]) if len(q)>2 and Polygon(q).buffer(0).distance(p)<6][:6])
