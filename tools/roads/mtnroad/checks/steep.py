# steep.py <json> <dump> : faces of earth over 1 ft high at the land's edge, grouped
import sys; AR=sys.argv[:]; sys.argv=['mtncheck.py',AR[1],AR[2],'waypoints.npy']; src=open('mtncheck.py').read(); pre=src[:src.index('op&=~steep')].rstrip()
import io,contextlib
GLB=globals()
with contextlib.redirect_stdout(io.StringIO()): exec(pre,GLB)
C=defaultdict(lambda:[0,0.])
for i in np.nonzero(hi)[0]: a,b=(lap(P[i])+off_(P[i])).split(' m ('); q=C[(int(a)//12*12,int(b.split()[0])//4*4)]; q[0]+=LN[i]; q[1]=max(q[1],gap[i]*39.4)
for k,(n,g) in sorted(C.items(),key=lambda q:-q[1][1])[:26]: print('%d m, %+d m off: %.1f m long, %.0f in high'%(k[0],k[1],n,g))
