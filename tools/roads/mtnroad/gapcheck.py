# plan-view raster of the wide road's top surfaces: open spots inside it, and spots where the top surface jumps
import json,numpy as np,collections
from PIL import Image,ImageDraw
d=json.load(open('C:/Users/mcgee/PSXWork/wt/mtnroads/Assets/PSXRacing/Art/BlowingRock/brock_wide.json')); wp=json.load(open('wp.json'))
use={'asphalt','gutter','curb','walk','concrete','median','verge','curbface'}
T=[];M=[]
for p in d['parts']:
    if p['m'] not in use: continue
    v=np.array(p['v'],float).reshape(-1,3); t=np.array(p['t']).reshape(-1,3); T.append(v[t]); M+= [p['m']]*len(t)
T=np.concatenate(T); M=np.array(M); print(len(T),'triangles')
px=0.04
def tile(cx,cz,r):
    n=int(2*r/px); H=np.full((n,n),-1e9); W=np.zeros((n,n),int); nm=sorted(use)
    x0,z0=cx-r,cz-r; b=T[:,:,[0,2]]; ok=(b[:,:,0].min(1)<cx+r)&(b[:,:,0].max(1)>x0)&(b[:,:,1].min(1)<cz+r)&(b[:,:,1].max(1)>z0)
    for q,m in zip(T[ok],M[ok]):
        X=(q[:,0]-x0)/px-.5; Z=(q[:,2]-z0)/px-.5; a,bb=max(0,int(np.floor(X.min()))),min(n-1,int(np.ceil(X.max()))); c,e=max(0,int(np.floor(Z.min()))),min(n-1,int(np.ceil(Z.max())))
        if a>bb or c>e: continue
        det=(X[1]-X[0])*(Z[2]-Z[0])-(X[2]-X[0])*(Z[1]-Z[0])
        if abs(det)<1e-9: continue
        gx,gz=np.meshgrid(np.arange(a,bb+1),np.arange(c,e+1)); u=((gx-X[0])*(Z[2]-Z[0])-(X[2]-X[0])*(gz-Z[0]))/det; w=((X[1]-X[0])*(gz-Z[0])-(gx-X[0])*(Z[1]-Z[0]))/det
        k=(u>=-1e-6)&(w>=-1e-6)&(u+w<=1+1e-6); y=q[0,1]+u*(q[1,1]-q[0,1])+w*(q[2,1]-q[0,1]); s=H[c:e+1,a:bb+1]; g=W[c:e+1,a:bb+1]; up=k&(y>s); s[up]=y[up]; g[up]=nm.index(m)+1
    return H,W,nm,x0,z0
def holes(cov):
    # open cells that do not reach the tile's rim
    n=cov.shape[0]; seen=cov.copy(); out=[]
    st=[(i,j) for i in range(n) for j in (0,n-1)]+[(j,i) for i in range(n) for j in (0,n-1)]; rim=[]
    def fill(st):
        got=[]
        while st:
            i,j=st.pop()
            if 0<=i<n and 0<=j<n and not seen[i,j]: seen[i,j]=True; got.append((i,j)); st+= [(i+1,j),(i-1,j),(i,j+1),(i,j-1)]
        return got
    fill(st)
    for i,j in np.argwhere(~seen):
        if not seen[i,j]: out.append(fill([(i,j)]))
    return out
if __name__=='__main__':
    tot=[]
    for i in range(1939,2360,5):
        x,y,z=wp[i]; H,W,nm,x0,z0=tile(x,z,20.0)
        for h in holes(W>0):
            a=len(h)*px*px
            if a<0.004: continue
            h=np.array(h); X,Z=x0+(h[:,1].mean()+.5)*px,z0+(h[:,0].mean()+.5)*px; e=[(h[:,1].max()-h[:,1].min()+1)*px,(h[:,0].max()-h[:,0].min()+1)*px]
            if any((X-q[0])**2+(Z-q[1])**2<0.25 for q in tot): continue
            r=h[:, :]; nb=collections.Counter(nm[W[k]-1] for i1,j1 in h for k in ((min(i1+1,W.shape[0]-1),j1),(max(i1-1,0),j1),(i1,min(j1+1,W.shape[0]-1)),(i1,max(j1-1,0))) if W[k]>0)
            s=min(range(1939,2360),key=lambda k:(wp[k][0]-X)**2+(wp[k][2]-Z)**2); tx,tz=wp[s+1][0]-wp[s-1][0],wp[s+1][2]-wp[s-1][2]; L=(tx*tx+tz*tz)**.5; lat=((X-wp[s][0])*tz-(Z-wp[s][2])*tx)/L
            tot.append((X,Z)); print('open at game %d m, %+.1f m across: %.3f m2, box %.2f x %.2f m, beside %s'%(s*4,lat,a,e[0],e[1],dict(nb)))
    print('open spots',len(tot))
