# trench.py <json> <dump> : the places of the trench check, by the lap and the distance off the road
import sys; AR=sys.argv[:]; sys.argv=['mtncheck.py',AR[1],AR[2],'waypoints.npy']; src=open('mtncheck.py').read(); h=src.split('# 1 folded faces, 2')[0]
import re
pre=src[:src.index('# 3 the stage through')]; tail=src[src.index('    # 11 the hill behind'):src.index('# 12 the rails')]
import io,contextlib
GLB=globals()
with contextlib.redirect_stdout(io.StringIO()): exec(pre,GLB)
HU=unary_union([shapely.Polygon(t) for t in T[hard][:,:,[0,2]]]); exec('if 1:\n'+tail,GLB)
b=[(lap(R[i])+off_(R[i]),tr[i]*3.28) for i in np.nonzero(bad)[0]]; C=defaultdict(lambda:[0,0])
for k,t in b: m,o=k.split(' m (');o=float(o.split()[0]); q=C[(int(m)//24*24,int(round(o/8)*8))]; q[0]+=1; q[1]=max(q[1],t)
for k,(n,t) in sorted(C.items(),key=lambda q:-q[1][1])[:24]: print('%d m, %+d m off: %d rim points, trench %.0f ft'%(k[0],k[1],n,t))
print(len(b),'of',len(R))
