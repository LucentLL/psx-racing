# furn.py TILEFILE x,z half : junctionFurniture near a place: every flat face (bars, stop bars) and how high it lies over the drawn ground/road surfaces under it. + = above, - = hidden under
import sys,struct,zlib,re,numpy as np
F,P,h=sys.argv[1:4]; px,pz=map(float,P.split(',')); h=float(h); z=zlib.decompressobj(-15).decompress(open(F,'rb').read()[16:]); org=np.frombuffer(z,'<f4',3,0).astype(float)
def rd(name,at=0):
    p=z.find(bytes([len(name)])+name.encode(),at); q=p+1+len(name); nv,=struct.unpack_from('<i',z,q); u=z[q+4]!=0; q+=5; v=np.frombuffer(z,'<f4',3*nv,q).reshape(-1,3)+org; q+=12*nv; col=None
    for k,sz in enumerate((12,16,4)):
        f=z[q]; q+=1
        if f:
            if k==2: col=np.frombuffer(z,'u1',4*nv,q).reshape(-1,4)
            q+=sz*nv
    uv=None
    for c in range(4):
        d=z[q]; q+=1
        if c==0 and d>=2: uv=np.frombuffer(z,'<f4',d*nv,q).reshape(-1,d)
        q+=4*d*nv
    ns,=struct.unpack_from('<i',z,q); q+=4; T=[]
    for k in range(ns): ni,=struct.unpack_from('<i',z,q); q+=4; T.append(np.frombuffer(z,'<u4' if u else '<u2',ni,q).reshape(-1,3).astype(int)); q+=ni*(4 if u else 2)
    return v,col,uv,T
v,col,uv,T=rd('junctionFurniture'); S=[]
for nm in('ground','roads'):
    a,_,_,t=rd(nm)
    for k,ix in enumerate(t): S.append((nm+str(k),a[ix]))
def top(x,zz):
    o=[]
    for nm,t in S:
        a,b,c=t[:,0][:,[0,2]],t[:,1][:,[0,2]],t[:,2][:,[0,2]]; w=(t[:,:,0].min(1)<=x)&(t[:,:,0].max(1)>=x)&(t[:,:,2].min(1)<=zz)&(t[:,:,2].max(1)>=zz)
        if not w.any(): continue
        a,b,c,q=a[w],b[w],c[w],t[w]; d=(b-a)[:,0]*(c-a)[:,1]-(b-a)[:,1]*(c-a)[:,0]; d=np.where(abs(d)<1e-9,1e-9,d); e=np.array([x,zz])-a; m=(e[:,0]*(c-a)[:,1]-e[:,1]*(c-a)[:,0])/d; n=((b-a)[:,0]*e[:,1]-(b-a)[:,1]*e[:,0])/d; g=(m>=-1e-4)&(n>=-1e-4)&(m+n<=1.0001)
        for r,mm,nn in zip(q[g],m[g],n[g]): o.append((float(r[0,1]+mm*(r[1,1]-r[0,1])+nn*(r[2,1]-r[0,1])),nm))
    return sorted(o,reverse=True)
if __name__=='__main__':
    tot=[]
    for k,ix in enumerate(T):
        t=v[ix]; mid=t.mean(1); n=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); ar=np.linalg.norm(n,axis=1)/2; flat=abs(n[:,1])>1.9*ar*.97; w=flat&(abs(mid[:,0]-px)<h)&(abs(mid[:,2]-pz)<h)&(ar>.05)
        for i in np.where(w)[0]:
            o=top(mid[i,0],mid[i,2])
            if o: tot.append((round(mid[i,1]-o[0][0],3),o[0][1],k,tuple(mid[i].round(2)),round(ar[i],2),tuple(col[ix[i,0]]) if col is not None else None,tuple(uv[ix[i,0]].round(3)) if uv is not None else None,n[i,1]>0))
    d=np.array([x[0] for x in tot]); print(len(d),'flat faces; under the surface',int((d<0).sum()),'; within 5 mm',int((abs(d)<.005).sum()),'; 2 to 30 cm over',int(((d>.02)&(d<.3)).sum()))
    for x in tot[::max(1,len(tot)//24)]: print(x)
