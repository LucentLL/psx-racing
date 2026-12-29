# drive_view.py <dump> <out.jpg> t:v:dir[:up] ... : the built stage from the driver's seat without the graphics card (flat colours, sun, haze); dir +1 = the way the lap runs
import sys; from yframe import *; import soup
G=soup.read(sys.argv[1]); W,H=960,540; F=W/2/math.tan(math.radians(34)); from built_colours import colour
sun=np.array([-.45,.75,.48]); sun/=np.linalg.norm(sun); TT=[];CC=[];GL=[]
for (n,m),t in G.items():
    c=np.tile(np.array(colour(n,m),float),(len(t),1))
    if 'Paint' in m: _,v=toY(t.mean(1)[:,[0,2]]); c[np.abs(v)<.5]=(226,178,40)
    nn=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); nn/=np.linalg.norm(nn,axis=1)[:,None]+1e-12; s=.5+.55*np.abs(nn@sun); TT.append(t); CC.append(c*s[:,None])
T=np.concatenate(TT); C=np.concatenate(CC); Sf=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith('SideRoad_W') or k[0]=='Road'])); mid=T.mean(1); o=[]
for a in sys.argv[3:]:
    q=[float(x) for x in a.split(':')]; t0,v0,dr=q[:3]; up=q[3] if len(q)>3 else 1.25
    E=Yf(np.array([t0]),v0)[0]; A=Yf(np.array([t0+25*dr]),v0)[0]; y=Sf.at([E])[0][0]; y2=Sf.at([A])[0][0]; y2=y if y2<-1e8 else y2; e=np.array([E[0],y+up,E[1]]); f=np.array([A[0],y2+up*.75,A[1]])-e; f/=np.linalg.norm(f); r=np.cross([0,1,0],f); r/=np.linalg.norm(r); u=np.cross(f,r); M=np.stack([r,u,f])
    near=np.hypot(*(mid[:,[0,2]]-E).T)<420; X=(T[near]-e)@M.T; K=C[near]; z=X[:,:,2]; ok=z.max(1)>.4; X,K,z=X[ok],K[ok],z[ok]; P=[];Kp=[]
    for x,c in zip(X[(z.min(1)<=.4)],K[(z.min(1)<=.4)]):
        p=[]
        for i in range(3):
            a_,b_=x[i],x[(i+1)%3]
            if a_[2]>.4: p.append(a_)
            if (a_[2]>.4)!=(b_[2]>.4): k=(.4-a_[2])/(b_[2]-a_[2]); p.append(a_+(b_-a_)*k)
        for i in range(1,len(p)-1): P.append([p[0],p[i],p[i+1]]); Kp.append(c)
    g=z.min(1)>.4; X=np.concatenate([X[g],np.array(P).reshape(-1,3,3)]); K=np.concatenate([K[g],np.array(Kp).reshape(-1,3)]); sx=W/2+F*X[:,:,0]/X[:,:,2]; sy=H/2-F*X[:,:,1]/X[:,:,2]; iz=1/X[:,:,2]
    vis=(sx.max(1)>0)&(sx.min(1)<W)&(sy.max(1)>0)&(sy.min(1)<H); sx,sy,iz,K=sx[vis],sy[vis],iz[vis],K[vis]; Z=np.zeros((H,W)); I=np.zeros((H,W,3)); g_=np.linspace(0,1,H)[:,None,None]; I[:]=np.array([150,180,215])*(1-g_)+np.array([214,222,228])*g_
    for k in range(len(sx)):
        x0,x1=max(0,int(sx[k].min())),min(W-1,int(sx[k].max())+1); y0,y1=max(0,int(sy[k].min())),min(H-1,int(sy[k].max())+1); de=(sx[k,1]-sx[k,0])*(sy[k,2]-sy[k,0])-(sx[k,2]-sx[k,0])*(sy[k,1]-sy[k,0])
        if x1<x0 or y1<y0 or abs(de)<1e-9: continue
        gx=np.arange(x0,x1+1)[None]+.5-sx[k,0]; gy=np.arange(y0,y1+1)[:,None]+.5-sy[k,0]; b1=(gx*(sy[k,2]-sy[k,0])-(sx[k,2]-sx[k,0])*gy)/de; b2=((sx[k,1]-sx[k,0])*gy-gx*(sy[k,1]-sy[k,0]))/de; i=(b1>=0)&(b2>=0)&(b1+b2<=1); zz=iz[k,0]+b1*(iz[k,1]-iz[k,0])+b2*(iz[k,2]-iz[k,0]); i&=zz>Z[y0:y1+1,x0:x1+1]
        if i.any(): Z[y0:y1+1,x0:x1+1][i]=zz[i]; h=np.exp(-1/zz[i]/900.)[:,None]; I[y0:y1+1,x0:x1+1][i]=K[k]*h+np.array([196,206,216])*(1-h)
    im=Image.fromarray(np.clip(I,0,255).astype(np.uint8)); ImageDraw.Draw(im).text((8,8),f'{t0:.0f} m, {"up" if dr>0 else "down"} the lap',fill=(255,255,0)); o.append(im)
w=2; s=Image.new('RGB',(W*w+4,(H+4)*math.ceil(len(o)/w)))
for i,im in enumerate(o): s.paste(im,((i%w)*(W+4),(i//w)*(H+4)))
s.save(sys.argv[2],quality=90); print(s.size)
