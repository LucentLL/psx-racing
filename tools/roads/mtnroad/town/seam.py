# seam.py <in.json> <out.json> : the joint of Main Street and Valley Boulevard as one piece: the land there is no rim (it was tucked into the old ground, a hollow 9 ft deep beside the walk), no dip to the lap's old shoulder, and the walk on the left goes on to the bridge as on the photo (read off main/v7750.jpg)
import sys,json,numpy as np,soup,shapely; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from hw import S; from ends import S0; from scipy.spatial import cKDTree; from shapely.ops import unary_union
d=json.load(open(sys.argv[1])); ss=np.arange(S0-60,S0+180,.1); C=S.at(ss); R=S.right(ss); KT=cKDTree(C); tr=lambda p: np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
def sv(P): i=KT.query(P)[1]; q=P-C[i]; return ss[i]+q[:,0]*-R[i][:,1]+q[:,1]*R[i][:,0],(q*R[i]).sum(1)
at=lambda s,v: S.at(np.asarray(s,float))+S.right(np.asarray(s,float))*np.asarray(v,float)[:,None]
HM=('asphalt','gutter','curb','gravel','concrete','walk'); near=lambda t: np.abs(sv(t.mean(1)[:,[0,2]])[0]-S0)<150
hard=[(p['m'],t[near(t)]) for p in d['parts'] if p['m'] in HM for t in [tr(p)]]; HU=unary_union([shapely.Polygon(x[:,[0,2]]).buffer(.004) for m,t in hard for x in t]); shapely.prepare(HU); CU=soup.Top(np.concatenate([t for m,t in hard if m=='curb'])); ALL=soup.Top(np.concatenate([t[near(t)] for p in d['parts'] if p['m'] not in('white','yellow','curbface') for t in [tr(p)]]))
hw=np.array([0.]); D_=lambda P: shapely.distance(HU,shapely.points(P))
A0,A1=-.35,7.
# 1 rim weights near the joint: by the distance from the pavement alone ; 2 no dip towards the joint
n1=n2=0
for p in d['parts']:
    if p['m'] not in('verge','floor'): continue
    V=np.array(p['v'],float).reshape(-1,3); w=np.array(p['w'],float); s,v=sv(V[:,[0,2]]); a=s-S0; m=(np.abs(a)<16)&(np.abs(v)<24)      # this road's own land only: unlimited it untucked the rim of the big road beside, 51 m off, and left a 33 in face there
    if not m.any(): continue
    dd=np.full(len(V),99.); dd[m]=D_(V[m][:,[0,2]]); wn=np.clip((dd-(d['band']-4.2))/4,0,1); ch=m&(wn<w); w[ch]=wn[ch]; n1+=int(ch.sum())
    m=(a>A0-.02)&(a<A1)&(v>4.5)&(v<24)&(dd>.6)
    if m.any(): y0=ALL.at(at(np.full(m.sum(),S0+A0-.1),v[m]))[0]; y1=ALL.at(at(np.full(m.sum(),S0+A1+.1),v[m]))[0]; ok=(y0>-1e8)&(y1>-1e8); f=(a[m]-A0)/(A1-A0); y=V[m,1]; V[m,1]=np.where(ok,np.maximum(y,y0+(y1-y0)*f),y); n2+=int(ok.sum())
    p['w']=[round(float(x),4) for x in w]; p['v']=[round(float(x),4) for x in V.ravel()]
# 3 the walk
E1=7853.; bk=np.array([(S0-.6,-6.15),(7760,-6.05),(7766,-6.2),(7772,-7.4),(7778,-8.2),(7790,-8.2),(7800,-8.6),(7810,-9.2),(7820,-9.8),(7830,-10.2),(7840,-10.0),(7853,-9.6)]); q=np.arange(S0,E1+.01,1.); vb=np.interp(q,*bk.T)
sc=np.arange(S0-1,E1+1,.5); vc=[]; yc=[]
for x in sc:
    vv=np.arange(-12,0,.02); P=at(np.full(len(vv),x),vv); y,_=CU.at(P); k=np.nonzero(y>-1e8)[0]; vc.append(vv[k[0]] if len(k) else np.nan); yc.append(y[k[1]] if len(k)>1 else np.nan)
vc,yc=np.array(vc),np.array(yc); print('curb found at %d of %d stations; its back from %.2f to %.2f m, most jump %.2f'%(np.isfinite(vc).sum(),len(vc),np.nanmin(vc),np.nanmax(vc),np.nanmax(np.abs(np.diff(vc))))); g=np.isfinite(vc); vc=np.interp(sc,sc[g],vc[g]); yc=np.interp(sc,sc[g],yc[g])
wd=np.interp(q,sc,vc)-vb; print('walk %.1f to %.1f m wide'%(wd.min(),wd.max()),[(int(a),round(b,1)) for a,b in zip(q[::12],wd[::12])]); vb=np.minimum(vb,np.interp(q,sc,vc)-1.2)
W=shapely.Polygon(np.vstack([at(q,vb),at(q[::-1],np.interp(q,sc,vc)[::-1]+.6)])).buffer(0).difference(HU); W=max(getattr(W,'geoms',[W]),key=lambda g:g.area).segmentize(1.); W=W.buffer(0); shapely.prepare(W)
def fy(P):      # height of the walk's own plane
    s,v=sv(P); return np.interp(s,sc,yc)+.02*np.maximum(0,np.interp(s,sc,vc)-v)
def land(P,y):      # beside its back and past its end the ground runs off it 1 to 1.8, up or down, until it meets the hill
    s,v=sv(P); on=(s>S0-.8)&(s<E1+9)&(v<np.interp(s,sc,vc)+.05); D=shapely.distance(W,shapely.points(P)); yb=fy(np.array([np.asarray(shapely.get_coordinates(shapely.line_interpolate_point(BL,shapely.line_locate_point(BL,x)))[0]) for x in shapely.points(P)])) if on.any() else y; return np.where(on,np.clip(y,yb-.55*D,yb+.55*D),y)
BL=shapely.LineString(np.vstack([at(q,vb),at(np.linspace(E1,E1,4),np.linspace(vb[-1],np.interp(E1,sc,vc),4))])); cut=0.
for p in d['parts']:
    if p['m'] not in('verge','floor','median'): continue
    V=np.array(p['v'],float).reshape(-1,3); s,v=sv(V[:,[0,2]]); 
    if not ((np.abs(s-S0-50)<75)&(np.abs(v)<25)).any(): continue
    U=np.array(p['u'],float).reshape(-1,2); T=np.array(p['t']).reshape(-1,3); Wt=np.array(p['w'],float) if p.get('w') else np.zeros(len(V)); P=shapely.polygons(V[T][:,:,[0,2]]); hit=shapely.intersects(P,W)&(shapely.area(P)>1e-7); X=[tuple(x) for x in V]; u=[tuple(x) for x in U]; wt=list(Wt); key={}; nt=[]
    for i in np.nonzero(hit)[0]:
        rest=P[i].difference(W); cut+=P[i].area-rest.area; a,b,c=V[T[i]]; M=np.array([[b[0]-a[0],c[0]-a[0]],[b[2]-a[2],c[2]-a[2]]]); Mi=np.linalg.inv(M); sg=np.sign(np.linalg.det(M))
        for g_ in getattr(rest,'geoms',[rest]):
            if g_.geom_type!='Polygon' or g_.area<1e-4: continue
            for t in shapely.constrained_delaunay_triangles(g_).geoms:
                z=np.array(t.exterior.coords)[:3]; z=z[::-1] if np.sign(np.cross(z[1]-z[0],z[2]-z[0]))!=sg else z; ix=[]
                for x in z:
                    j=next((int(k) for k in T[i] if abs(V[k,0]-x[0])<2e-3 and abs(V[k,2]-x[1])<2e-3),None); k_=(round(x[0],3),round(x[1],3))
                    if j is None:
                        if k_ not in key: e=Mi@(x-a[[0,2]]); key[k_]=len(X); X.append((x[0],a[1]+e[0]*(b[1]-a[1])+e[1]*(c[1]-a[1]),x[1])); u.append(tuple(U[T[i][0]]+e[0]*(U[T[i][1]]-U[T[i][0]])+e[1]*(U[T[i][2]]-U[T[i][0]]))); wt.append(Wt[T[i][0]]+e[0]*(Wt[T[i][1]]-Wt[T[i][0]])+e[1]*(Wt[T[i][2]]-Wt[T[i][0]]))
                        j=key[k_]
                    ix.append(j)
                nt.append(ix)
    V=np.array(X); s,v=sv(V[:,[0,2]]); m=(s>S0-.8)&(s<E1+9)&(v<-2)&(np.abs(v)<30); 
    if m.any(): V[m,1]=land(V[m][:,[0,2]],V[m,1])
    T=np.vstack([T[~hit]]+([np.array(nt)] if nt else [])); p['v']=[round(float(x),4) for x in V.ravel()]; p['u']=[round(float(x),5) for x in np.array(u).ravel()]; p['t']=[int(x) for x in T.ravel()]
    if p.get('w'): p['w']=[round(float(np.clip(x,0,1)),4) for x in wt]
# 4 one line of heights on both sides of the joint: at the places across that both sides have, the mean of the two; let out over 4 m
ND=np.array([-17.2,-14.42,-11.65,-8.88,-7.5,-6.8,-6.12,3.31,6.09,8.87,11.64,14.42,17.2]); LD=[(p,np.array(p['v'],float).reshape(-1,3)) for p in d['parts'] if p['m'] in('verge','floor')]; LD=[(p,V)+sv(V[:,[0,2]]) for p,V in LD]; TP=soup.Top(np.concatenate([tr(p)[near(tr(p))] for p,V,s,v in LD])); ya=TP.at(at(np.full(len(ND),S0-.12),ND))[0]; yb=TP.at(at(np.full(len(ND),S0+.12),ND))[0]; ok=(ya>-1e8)&(yb>-1e8); ND,ya,yb=ND[ok],ya[ok],yb[ok]; ym=(ya+yb)/2; print('joint, heights apart in:',[(round(float(a),1),round(float(b-c)*39.4)) for a,b,c in zip(ND,yb,ya)])
for p,V,s,v in LD:
    a_=s-S0; m=(np.abs(a_)<4)&(np.abs(v)<17.3)&((v<-6.1)|(v>3.4))
    if not m.any(): continue
    e=np.interp(v[m],ND,ym); own_=np.where(a_[m]<=0,np.interp(v[m],ND,ya),np.interp(v[m],ND,yb)); f=1-np.abs(a_[m])/4; at0=np.abs(a_[m])<.06; V[m,1]=np.where(at0,e,V[m,1]+(e-own_)*f); p['v']=[round(float(x),4) for x in V.ravel()]
tt=[np.array(t.exterior.coords)[:3] for t in shapely.constrained_delaunay_triangles(W).geoms]; tt=np.array([t if np.cross(t[1]-t[0],t[2]-t[0])<0 else t[::-1] for t in tt]); Q,ix=np.unique(np.round(tt.reshape(-1,2),4),axis=0,return_inverse=True); s,v=sv(Q); k=next(p for p in d['parts'] if p['m']=='walk'); r=tr(k)[0]; sgn=np.cross((r[1]-r[0])[[0,2]],(r[2]-r[0])[[0,2]]); T=ix.reshape(-1,3); T=T if (sgn<0) else T[:,::-1]
kk=next(p['k'] for p in d['parts'] if p['m']=='verge' and (np.abs(sv(np.array(p['v'],float).reshape(-1,3)[:,[0,2]])[0]-S0-40)<4).any()); d['parts'].append(dict(k,k=kk,m='walk',v=[round(float(x),4) for x in np.stack([Q[:,0],fy(Q),Q[:,1]],1).ravel()],u=[round(float(x),4) for x in np.stack([s-S0,v],1).ravel()],t=[int(x) for x in T.ravel()],w=[]))
d['pave'].append({'p':[round(float(x),3) for x in np.array(W.simplify(.03).exterior.coords)[:-1].ravel()]})
A=soup.Top(np.concatenate([tr(p) for p in d['parts'] if p['m'] not in('white','yellow','curbface')])); G=np.stack([np.array(d['gx'])*2.,np.array(d['gz'])*2.],1); s,v=sv(G); m=(s>S0-3)&(s<E1+10)&(np.abs(v)<17); y,_=A.at(G[m]); gy=np.array(d['gy'],float); o=gy[m].copy(); gy[m]=np.where(y>-1e8,y,gy[m]); d['gy']=[round(float(x),3) for x in gy]
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False); print('joint: %d rim weights off, %d points without the dip, walk %.0f m2 laid, %.0f m2 land out, field moved %.2f m most'%(n1,n2,W.area,cut,np.abs(gy[m]-o).max()))
