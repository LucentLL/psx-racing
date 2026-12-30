# linefull.py <file.json> <waypoints.npy> [out.json] : an edge line beside a gutter must keep its width: FAIL = a stretch where less than 3 in of it is left (cut to teeth by the gutter). With an output file every such stretch is laid anew, 4.5 in wide, 2 in clear of the gutter's lip, running into the untouched line at both ends
import sys,json,numpy as np,soup,safejson
d=json.load(open(sys.argv[1])); W=np.load(sys.argv[2]); tri=lambda m:np.concatenate([np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)] for p in d['parts'] if p['m']==m and len(p['t'])]); up=lambda t:t[soup.up(t)]
TG=soup.Top(up(tri('gutter'))); TA=soup.Top(up(tri('asphalt'))); TW=soup.Top(up(tri('white'))); ST=.5; DV=.015; vv=np.arange(1.2,14,DV); bad=0; laid=0; at=set()
c=np.r_[0,np.cumsum(np.hypot(*np.diff(W[:,[0,2]],axis=0).T))]; q=[p for p in d['parts'] if p['m']=='white' and len(p['t'])]; lo,hi=1e9,-1e9
from scipy.spatial import cKDTree; K=cKDTree(W[:,[0,2]]); idx=np.unique(K.query(tri('white')[:,:,[0,2]].mean(1))[1]); N=len(W); GC=cKDTree(tri('gutter')[:,:,[0,2]].mean(1))
def fr(i): a=int(i); f=i-a; b=W[(a+1)%N]; t=(b-W[a])[[0,2]]; a0,a2=W[a-1],W[(a+2)%N]; t0=(b-a0)[[0,2]]; t1=(a2-W[a])[[0,2]]; t=t0/np.hypot(*t0)*(1-f)+t1/np.hypot(*t1)*f; return (W[a]*(1-f)+b*f)[[0,2]],t/np.hypot(*t)
for side in(-1,1):
    S=np.arange(idx.min(),idx.max(),ST/4); R=np.zeros((len(S),4)); cg=GC.query(W[S.astype(int)%N][:,[0,2]])[0]; use=np.where(cg<15)[0]; LF=[float(x) for x in __import__('os').environ.get('LF_AT','').split(',') if x]; use=use if not LF else use[np.array([min(abs(S[j]*4-x) for x in LF)<45 for j in use])]      # only where a gutter lies near the lap
    for q0 in range(0,len(use),300):
        J=use[q0:q0+300]; X=[]
        for j in J: p,t=fr(S[j]); X.append(p+np.array([t[1],-t[0]])*side*vv[:,None])
        X=np.concatenate(X); G_=(TG.at(X)[0]>-1e8).reshape(len(J),-1); W_=(TW.at(X)[0]>-1e8).reshape(len(J),-1)
        for j,g,w in zip(J,G_,W_):
            if not g.any(): continue
            e=vv[g][0]; k=w&(vv>e-.42)&(vv<e+.12); R[j]=(e,k.sum()*DV,vv[k].min() if k.any() else 0,vv[k].max() if k.any() else 0)
    has=R[:,1]>0; thin=has&(R[:,1]<.075); 
    near=np.array([has[max(0,j-8):j+9].any() for j in range(len(S))])&(R[:,0]>0)      # a gap of the teeth belongs to the line
    gap=near&~has&np.array([thin[max(0,j-8):j+9].any() for j in range(len(S))]); f=thin|gap; bad+=thin.sum()*ST
    for s in S[f]: at.add(int(s*4//20*20))
    if len(sys.argv)<4: continue
    g=np.array([f[max(0,j-6):j+7].any() for j in range(len(S))])&(R[:,0]>0); g&=np.array([has[max(0,j-4):j+5].any() for j in range(len(S))]); j=0
    while j<len(S):
        if not g[j]: j+=1; continue
        k=j
        while k+1<len(S) and g[k+1] and abs(R[k+1,0]-R[k,0])<.35: k+=1
        if k-j>=3:
            e=R[j:k+1,0]; e=np.array([np.median(e[max(0,a-2):a+3]) for a in range(len(e))]); ou=e-.05; n=k-j+1
            for a,b in((0,1),(n-1,-1)):      # run into the line that is there
                if not f[j+a] and R[j+a,1]>=.09:
                    df=R[j+a,3]-ou[a]
                    for m in range(min(n,8)): ou[a+b*m]+=df*(1-m/8)
            Pp=[]; 
            for a in range(n):
                p,t=fr(S[j+a]); r=np.array([t[1],-t[0]])*side; Pp.append((p+r*(ou[a]-.115),p+r*ou[a]))
            L=np.array([x[0] for x in Pp]); O=np.array([x[1] for x in Pp]); yl=TA.at(L)[0]; yo=TA.at(O)[0]; ok=(yl>-1e8)&(yo>-1e8)
            if not ok.all(): j=k+1; continue
            import shapely; Z=shapely.Polygon(np.r_[L,O[::-1]]).buffer(.22,cap_style='flat'); tgt=None
            for p in q:
                V=np.array(p['v'],float).reshape(-1,3); T=np.array(p['t'],int).reshape(-1,3); C=V[T].mean(1)[:,[0,2]]; h=shapely.contains_xy(Z,C[:,0],C[:,1])
                if h.any(): 
                    if tgt is None or h.sum()>tgt[1]: tgt=(p,h.sum())
                    # keep what sticks out of the ends of the stretch: cut, never drop
                    keep=[tuple(x) for x in T[~h]]; nv=list(map(tuple,V)); extra=[]
                    for x in T[h]:
                        rest=shapely.Polygon(V[x][:,[0,2]]).difference(Z)
                        if rest.area<1e-3: continue
                        for z in getattr(shapely.constrained_delaunay_triangles(rest),'geoms',[]):
                            xy=np.array(z.exterior.coords)[:3]; M=np.c_[V[x][:,[0,2]],np.ones(3)]; yy=np.c_[xy,np.ones(3)]@np.linalg.solve(M,V[x][:,1]); b=len(nv); nv+=[(xy[u][0],yy[u],xy[u][1]) for u in range(3)]; s0=np.cross(np.subtract(nv[b+1],nv[b]),np.subtract(nv[b+2],nv[b]))[1]; extra.append((b,b+1,b+2) if s0>0 else (b,b+2,b+1))
                    old=len(V); p['v']=[round(float(z),4) for x in nv for z in x]; add=len(nv)-old
                    for key,dim in(('u',2),('w',None)):
                        if key in p and p[key]:
                            dm=len(p[key])//old; p[key]=list(p[key])+[0]*(dm*add) if key=='u' else list(p[key])+list(p[key][-dm:])*add
                    p['t']=[int(z) for x in keep+extra for z in x]
            p=tgt[0] if tgt else q[0]; V=np.array(p['v'],float).reshape(-1,3); b=len(V); nv=[]
            for a in range(n): nv+=[(L[a][0],yl[a]+.012,L[a][1]),(O[a][0],yo[a]+.012,O[a][1])]
            T=[]
            for a in range(n-1):
                for x in((2*a,2*a+1,2*a+2),(2*a+1,2*a+3,2*a+2)):
                    s0=np.cross(np.subtract(nv[x[1]],nv[x[0]]),np.subtract(nv[x[2]],nv[x[0]]))[1]; T.append(x if s0>0 else (x[0],x[2],x[1]))
            for key in('u','w'):
                if key in p and p[key]: dm=len(p[key])//b; p[key]=list(p[key])+(list(p[key][-dm:])*len(nv))
            p['v']=list(p['v'])+[round(float(z),4) for x in nv for z in x]; p['t']=list(p['t'])+[int(b+z) for x in T for z in x]; laid+=(n-1)*ST
        j=k+1
if len(sys.argv)>3: safejson.save(d,sys.argv[3]); print('laid anew %.0f m of line'%laid)
print('FAIL' if bad>2 else 'ok  ',sys.argv[1].split('/')[-1],'%.0f m of edge line cut thinner than 3 in, at m'%bad,sorted(at))
