# fieldfix.py <in.json> <out.json> : the field the stage's own ground follows beside a laid stretch, from the survey itself past the laid land. FAULT 12-29: the survey was read only to 16 m from the pavement and carried on in straight planes
# beyond: at 30 to 46 m the field lay up to 150 ft off, and the ground there fell away beside side roads. CHECK: no field place more than 3 ft off the survey (its offset near the road taken off).
import sys; AR=sys.argv[:]; src=open('rearm.py').read(); sys.argv=['rearm.py',AR[1],AR[1]]; exec(src[:src.index("SPEC=[")])
from scipy.spatial import cKDTree
if len(AR)>3 and AR[3]!='-':
    from stages import Stage; S=Stage(AR[3])
G=np.stack([np.array(d['gx'])*2.,np.array(d['gz'])*2.],1); g=np.array(d['gy'],float); sd=np.array(d['sd'],float); need=np.nonzero(sd>3.)[0]
def one(X):
    o=[]
    for k in range(0,len(X),30000):
        lo,la=S.ll(X[k:k+30000,0],X[k:k+30000,1]); a,b=W_+'_tmp/rq_%d.json'%__import__('os').getpid(),W_+'_tmp/rh_%d.json'%__import__('os').getpid(); json.dump([[round(float(x),8),round(float(y),8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',W_+'lidarnan.mjs',a,b],capture_output=True,text=True); assert r.returncode==0,r.stderr[-300:]; o.append(np.array([np.nan if x is None else x for x in json.load(open(b))],float))
    return np.concatenate(o)-S.j['baseM']
h=one(G[need]); ok=np.isfinite(h)&(np.abs(h)<900); K=cKDTree(G[need][ok]); _,i=K.query(G[need],k=9); H=np.median(h[ok][i],1); nr=np.nonzero(sd[need]<10.)[0]; q=g[need][nr]-H[nr]; good=np.abs(q-np.median(q))<3.; T=cKDTree(G[need][nr][good]); qq=q[good]
_,j=T.query(G[need],k=60); off=np.median(qq[j],1); new=H+off; w=np.clip((sd[need]-10.)/3.,0,1); was=np.abs(g[need]-new); far=sd[need]>13; g2=g.copy(); g2[need]=g[need]+(new-g[need])*w
print('field: %d places, survey has all but %d; past 13 m off the survey by more than 3 ft: %.1f %% before (most %.0f ft), %.1f %% now; offset near the road %.2f m in the middle'%(len(g),(~ok).sum(),(was[far]>.91).mean()*100,was[far].max()*3.28,(np.abs(g2[need]-new)[far]>.91).mean()*100,np.median(off)))
d['gy']=[round(float(x),2) for x in g2]; json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False)
