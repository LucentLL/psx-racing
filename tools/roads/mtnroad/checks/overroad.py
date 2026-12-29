# overroad.py <in.json> : CHECK on the file alone, before any build: does the laid land stand over a side road as the game draws it (first 25 m, every 1.6 ft)? FAULT 12-29: 54 % of one drive's first 60 ft under land, found only after a build
import sys,json; AR=sys.argv[:]
if not any(r.get('cont')==3 for r in json.load(open(AR[1]))['roads']): print('ok   no side roads'); sys.exit()
src=open('banks.py',encoding='utf-8').read(); sys.argv=['x',AR[1],AR[1]]; exec(src[:src.index("fill=lambda")])
T=[tri(p) for p in d['parts'] if p['m'] in('verge','floor','median')]; T=np.concatenate(T) if T else np.zeros((0,3,3)); C=T.mean(1)[:,[0,2]] if len(T) else np.zeros((0,2)); bad=0
def top(T,X):
    a,b,c=T[:,0],T[:,1],T[:,2]; D=(b[:,2]-c[:,2])*(a[:,0]-c[:,0])+(c[:,0]-b[:,0])*(a[:,2]-c[:,2]); D=np.where(np.abs(D)<1e-9,1e-9,D); x=X[:,:1]; z=X[:,1:]
    u=((b[:,2]-c[:,2])*(x-c[:,0])+(c[:,0]-b[:,0])*(z-c[:,2]))/D; v=((c[:,2]-a[:,2])*(x-c[:,0])+(a[:,0]-c[:,0])*(z-c[:,2]))/D; w=1-u-v; y=u*a[:,1]+v*b[:,1]+w*c[:,1]; return np.where((u>=-1e-6)&(v>=-1e-6)&(w>=-1e-6),y,-1e9).max(1)
for R in RO:
    r,L,c,y,_,b=R; q=np.arange(.75,min(25.,c[-1]),.5); P=np.array(r['xz'],float).reshape(-1,2); near=np.hypot(*(C-P[0]).T)<45; t=T[near]
    if not len(t) or not len(q): continue
    p=np.array([L.interpolate(k).coords[0] for k in q]); g=np.array([np.subtract(L.interpolate(min(k+.5,c[-1])).coords[0],L.interpolate(max(k-.5,0)).coords[0]) for k in q]); g/=np.hypot(*g.T)[:,None]; n=o=0; w=[]
    for lat in np.linspace(-.42,.42,5)*r['w']:
        X=p+np.c_[g[:,1],-g[:,0]]*lat; h=drawn(R,X,q,np.interp(q,c,y)); e=top(t,X)-h; k=e>.0; free=~shapely.contains_xy(HA,X[:,0],X[:,1]); n+=free.sum(); o+=(k&free).sum(); w+=[(round(float(e[i]*39.4),1),round(float(q[i]),1),round(float(lat),1)) for i in np.nonzero(k&free)[0]]
    f=o/max(n,1); bad+=f>.01
    if f>.01: print('FAIL land over the side road at %d m (%s): %.0f %% of its first %.0f m, worst %s (inches, metres out, metres right)'%(r['st'],r['name'] or r['cls'],f*100,q[-1],sorted(w)[-3:]))
for R in RO:      # no step in its own line: FAULT 12-29, 1 to 2 ft up within 3 ft where the lowered mouth ended
    r,L,c,y,_,b=R; q=np.arange(0,min(45.,c[-1]),.5); P=np.array([L.interpolate(k).coords[0] for k in q]); h=drawn(R,P,q,np.interp(q,c,y)); g=np.diff(h)/.5; j=np.abs(g[2:]-g[:-2]) if len(g)>4 else np.zeros(1); i=int(j.argmax())
    if j.max()>.16: bad+=1; print('FAIL step in the side road at %d m (%s): grade %.0f %% to %.0f %% within 3 ft, %.0f m out'%(r['st'],r['name'] or r['cls'],g[i]*100,g[i+2]*100,q[i+1]))
print('ok   no land over the side roads, no step in them' if not bad else '%d faults at side roads'%bad)
