# paintlie.py <file.json> [out.json] : a paint face is flat between its corners, the pavement under it bends: where the face goes under the pavement (or stands clear of it) it is cut
# into pieces of at most 16 in and every corner laid 1/2 in over what is there. 12-29, build 9: 35 faces, one edge line of the Parkway road at 4,296 to 4,305 m and bay lines of the lots, all of this one kind.
import json,sys,numpy as np,soup,safejson
d=json.load(open(sys.argv[1])); S=[]
def tri(p): return np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)]
for p in d['parts']:
    if p['m'] not in('white','yellow','curbface','ramp') and len(p['t']): S.append(tri(p))
S=np.concatenate(S); S=S[soup.up(S)]; TS=soup.Top(S); B=[]; n=6
for i in range(n+1):
    for j in range(n+1-i): B.append((i/n,j/n,1-(i+j)/n))
B=np.array(B); bad=laid=0; at=[]
W=np.load('waypoints.npy')[:,[0,2]]; from scipy.spatial import cKDTree; KD=cKDTree(W)
for p in d['parts']:
    if p['m'] not in('white','yellow') or not len(p['t']): continue
    T=tri(p); Q=np.einsum('bk,tkc->tbc',B,T); y=TS.at(Q[...,[0,2]].reshape(-1,2))[0].reshape(len(T),-1); h=np.where(y>-1e8,Q[...,1]-y,np.nan); ok=np.isfinite(h).any(1); lo=np.where(ok,np.nanmin(np.where(np.isfinite(h),h,9),axis=1),1); hi=np.where(ok,np.nanmax(np.where(np.isfinite(h),h,-9),axis=1),0)
    f=np.flatnonzero((lo<.004)|(hi>.035)); bad+=len(f)
    if not len(f): continue
    at+=[int(KD.query(T[i].mean(0)[[0,2]])[1]*4) for i in f]; V=np.array(p['v'],float).reshape(-1,3); U=np.array(p['u'],float).reshape(-1,2) if len(p.get('u') or ()) else None; I=np.array(p['t'],int).reshape(-1,3); nv,nu,nt=[],[],[]; keep=np.ones(len(I),bool); hasw=len(p.get('w') or ())>0
    for i in f:
        t=T[i]; u=U[I[i]] if U is not None else np.zeros((3,2)); st=[(t,u)]; fin=[]
        while st:
            a,b=st.pop(); L=np.linalg.norm(a-np.roll(a,-1,0),axis=1); k=int(np.argmax(L))
            if L[k]<.41: fin.append((a,b)); continue
            k1,k2=(k+1)%3,(k+2)%3; m=(a[k]+a[k1])/2; mu=(b[k]+b[k1])/2; st+=[(np.array([a[k],m,a[k2]]),np.array([b[k],mu,b[k2]])),(np.array([m,a[k1],a[k2]]),np.array([mu,b[k1],b[k2]]))]
        A=np.array([a for a,_ in fin]); Y=TS.at(A[...,[0,2]].reshape(-1,2))[0].reshape(-1,3); A[...,1]=np.where(Y>-1e8,Y+.013,A[...,1]); b0=len(V)+len(nv); nv+=list(A.reshape(-1,3)); nu+=list(np.array([b for _,b in fin]).reshape(-1,2)); nt+=list(range(b0,b0+3*len(fin))); keep[i]=False; laid+=len(fin)
    p['v']=[round(float(x),4) for x in np.r_[V.ravel(),np.ravel(nv)]]; p['t']=[int(x) for x in I[keep].ravel()]+[int(x) for x in nt]
    if U is not None: p['u']=[round(float(x),4) for x in np.r_[U.ravel(),np.ravel(nu)]]
    if hasw: p['w']=list(p['w'])+[0.]*len(nv)
print(('FAIL ' if bad>5 else 'ok   ')+'%s %d paint faces go under the pavement or stand clear of it, at m %s'%(sys.argv[1].split('/')[-1],bad,sorted({x//20*20 for x in at})[:30]))
if len(sys.argv)>2: print('   %d faces laid in their place'%laid); safejson.save(d,sys.argv[2])
