# uc/medianside.py SET_IN SET_OUT PROFILE JUNCTION : the median side of a half road's crossing becomes the lane plan's left edge, also at its two rows (12-30: 11027 was 8 to 15 ft too narrow there, the yellow line and the dots fell outside)
import sys,os,csv,json,shutil,numpy as np; sys.path[:0]=['uc']; import olblock as O
S,D,PF,J=sys.argv[1:5]; J=int(J); fl=lambda s:float(s) if s else np.nan; P={}
for r in csv.DictReader(open(PF),delimiter='\t'): P.setdefault(int(r['piece']),[]).append((fl(r['piece_s_m']),fl(r['left_edge_x']),fl(r['left_edge_z']),r['road'],fl(r['station_m'])))
h,B,rest=O.read(S+'/charlotte_outlines.bytes'); b=next(x for x in B if x['own']==J); A=b['arms']; g=b['ring']; at=lambda q:next(i for i,v in enumerate(g) if (v[0]-q[0])**2+(v[1]-q[1])**2<4e-4)
L_=lambda e:P.get(e,[]); i=next(i for i in range(len(A)) if A[i][1]==1 and A[(i+1)%len(A)][1]==0 and {x[3] for x in L_(A[i][0])}&{x[3] for x in L_(A[(i+1)%len(A)][0])}); u,v=A[i],A[(i+1)%len(A)]; road=({x[3] for x in L_(u[0])}&{x[3] for x in L_(v[0])}).pop()
row=lambda e,s:(lambda a:np.array([np.interp(s,a[:,0],a[:,q]) for q in(1,2)]))(np.array(sorted(x[:3] for x in P[e] if x[3]==road and np.isfinite(x[1]))))
kE={int(l.split('\t')[0]):float(l.split('\t')[1]) for l in open(os.environ['LEN'])} if os.environ.get('LEN') else {}; JS=json.load(open(S+'/outlines145.json')); j=next(x for x in JS if x['junction']==J); sv=next(r['s'] for r in j['rows'] if r['piece']==v[0])
a,c=at(u[4]),at(v[3]); n=len(g); keep=[(g[(c+q)%n],b['flag'][(c+q)%n]) for q in range(1,(a-c)%n)]   # behind v's row round to u's right corner
nu,nv=row(u[0],u[2]),row(v[0],sv); mid=[(x[0],x[1],x[2]) for x in P[u[0]] if x[3]==road and x[0]<u[2]-1.5]; mid=[(x[1],x[2]) for x in sorted(mid,reverse=True)]; m2=[(x[1],x[2]) for x in sorted((x for x in P[v[0]] if x[3]==road and x[0]>sv+1.5),reverse=True)]
ch=[tuple(nu)]+mid+m2+[tuple(nv)]; ch=[ch[0]]+[q for k,q in enumerate(ch[1:-1]) if k%2==0]+[ch[-1]]; print('row',u[0],np.round(u[4],2),'->',np.round(nu,2),' row',v[0],np.round(v[3],2),'->',np.round(nv,2)); print('chain',np.round(ch,1).tolist())
b['ring']=[tuple(map(float,q)) for q in ch]+[q for q,_ in keep]; b['flag']=[0]*len(ch)+[f for _,f in keep]; u[4]=tuple(map(float,nu)); v[3]=tuple(map(float,nv))
from shapely.geometry import Polygon
G=Polygon(b['ring']); print('valid',G.is_valid,'ccw',G.exterior.is_ccw,'%.0f sq m, was %.0f'%(G.area,Polygon(g).area)); assert G.is_valid and G.exterior.is_ccw; os.makedirs(D,exist_ok=True); [shutil.copy(S+'/'+f,D) for f in os.listdir(S) if os.path.isfile(S+'/'+f)]
O.write(D+'/charlotte_outlines.bytes',h,B,rest); r2=lambda q:[round(float(q[0]),2),round(float(q[1]),2)]; j['outline']=[r2(q) for q in b['ring']]; [r.update(left=r2(nu)) for r in j['rows'] if r['piece']==u[0]]; [r.update(right=r2(nv)) for r in j['rows'] if r['piece']==v[0]]; json.dump(JS,open(D+'/outlines145.json','w'))
