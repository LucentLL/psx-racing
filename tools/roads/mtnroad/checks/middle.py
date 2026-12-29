# middle.py <joined.json> <the accepted single piece.json> <waypoints.npy> <out.json> : the joined file with the accepted piece exactly as it is (its parts, its land, its side roads), so that a build of the whole can only differ from the accepted one at the other pieces
import sys,json,numpy as np; from scipy.spatial import cKDTree
J,A=(json.load(open(f)) for f in sys.argv[1:3]); wp=np.load(sys.argv[3]); K=cKDTree(wp[:,[0,2]]); a,b=A['from'],A['to']; st=lambda X:K.query(np.asarray(X,float))[1]*4.
V={}
for p in J['parts']: V.setdefault(p['k'],[]).append(np.array(p['v'],float).reshape(-1,3)[:,[0,2]])
own=sorted(k for k,v in V.items() if a-2<=np.median(st(np.concatenate(v)))<=b+4); ka=sorted({p['k'] for p in A['parts']}); assert len(own)==len(ka),(own,ka); M=dict(zip(ka,own))
J['parts']=[p for p in J['parts'] if p['k'] not in own]+[dict(p,k=M[p['k']]) for p in A['parts']]; J['parts'].sort(key=lambda p:p['k'])
F={(x,z):i for i,(x,z) in enumerate(zip(J['gx'],J['gz']))}; S=st(np.stack([np.array(A['gx'])*2.,np.array(A['gz'])*2.],1)); n=0; miss=0
for i,k in enumerate(zip(A['gx'],A['gz'])):
    if not a+4<=S[i]<=b-12: continue
    j=F.get(k)
    if j is None: miss+=1; continue
    if J['sd'][j]<A['sd'][i]-.05: continue      # nearer to another piece's pavement
    n+=abs(J['gy'][j]-A['gy'][i])>.002; J['gy'][j]=A['gy'][i]
R=[]
for r in J['roads']: q=next((q for q in A['roads'] if abs(q['st']-r['st'])<1),None); R.append(q or r)
J['roads']=R; json.dump(J,open(sys.argv[4],'w'),separators=(',',':'),allow_nan=False); print('middle taken over: %d chunks, %d land heights changed, %d not in the joined file, side roads %d'%(len(own),n,miss,sum(any(q is r for r in R) for q in A['roads'])))
