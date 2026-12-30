# drivebank.py <in.json> <dump.txt> <stage> <out.json> : land laid beside a side road that stands more than 4 in lower than the survey has it against that road comes up to the survey (12-29: pits up to 55 in long the drives of Valley Boulevard; mtncheck "no pit beside the side roads").
# The heights of the road itself come from the build (dump), not from the file: the game eases them. Works 1 to 44 m out, up to 10 ft past the road's edge, fading out over the last 3 ft.
import sys,json,numpy as np,soup,safejson; A=sys.argv[:]; src=open('rearm.py').read(); sys.argv=['rearm.py',A[1],A[1]]; exec(src[:src.index("SPEC=[")])
from stages import Stage; S=Stage(A[3]); G=soup.read(A[2]); q=np.concatenate([G[k] for k in G if k[0].startswith('SideRoad_') and 'Edge' not in k[0] and not k[0].startswith('SideRoad_W')]); SR=soup.Top(q[soup.up(q)])
import shapely
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); HT=np.concatenate([tri(p) for p in d['parts'] if p['m'] in('asphalt','gutter','curb','walk','ramp')]); HU=shapely.union_all(shapely.polygons(HT[:,:,[0,2]])).buffer(.05); shapely.prepare(HU); n=0; most=0.; out={}
for r in d['roads']:
    if r.get('cont')!=3: continue
    P=np.array(r['xz'],float).reshape(-1,2); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s=np.arange(0.,min(c[-1]-1,46.),.25); C=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); T=np.gradient(C,axis=0); T/=np.hypot(*T.T)[:,None]; N=np.stack([T[:,1],-T[:,0]],1); hw=r['w']/2; mid=SR.at(C)[0]; ok=mid>-1e8
    if ok.sum()<8: continue
    mid=np.interp(s,s[ok],mid[ok]); g0=lidar(C); L=shapely.LineString(C)
    for p in d['parts']:
        if p['m'] not in('verge','floor'): continue
        V=np.array(p['v'],float).reshape(-1,3); i=np.flatnonzero((V[:,0]>C[:,0].min()-9)&(V[:,0]<C[:,0].max()+9)&(V[:,2]>C[:,1].min()-9)&(V[:,2]<C[:,1].max()+9))
        if not len(i): continue
        X=V[i][:,[0,2]]; k=np.hypot(X[:,None,0]-C[None,:,0],X[:,None,1]-C[None,:,1]).argmin(1); lat=np.abs(((X-C[k])*N[k]).sum(1)); al=np.abs(((X-C[k])*T[k]).sum(1)); m=(lat<hw+3)&(al<.4)&(s[k]>1)&~shapely.contains_xy(HU,X[:,0],X[:,1]); i,X,k,lat=i[m],X[m],k[m],lat[m]
        if not len(i): continue
        ds=np.maximum(np.nan_to_num(g0[k]-lidar(X),nan=9.),0); want=np.where(lat<hw+.2,mid[k]-.12,mid[k]-ds-.08); dy=want-V[i,1]; f=np.clip((hw+3-lat)/.9,0,1)*np.clip((46-s[k])/3,0,1); u=(dy>.1)&(dy<2.5)
        if u.any(): V[i[u],1]+=(dy*f)[u]; n+=int(u.sum()); most=max(most,float((dy*f)[u].max())); e=out.setdefault('%s %d'%(r['name'] or r['cls'],r['st']),[0,0.]); e[0]+=int(u.sum()); e[1]=max(e[1],round(float((dy*f)[u].max()*39.4),0)); p['v']=[round(float(x),4) for x in V.ravel()]
safejson.save(d,A[4]); print(n,'corners of land raised, most %.0f in:'%(most*39.4),dict(sorted(out.items(),key=lambda x:-x[1][1])[:14]))
