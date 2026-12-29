# stack.py BAKEDIR TX,TZ x,z half : every triangle of the finished tile whose middle lies in a square: mesh number, submesh, count, y range, u range; and the top surface's y at the middle
import sys,struct,zlib,numpy as np; D,T,P,h=sys.argv[1:5]; tx,tz=map(int,T.split(',')); px,pz=map(float,P.split(',')); h=float(h)
b=open('%s/t%d_%d.bin'%(D,tx,tz),'rb').read()[16:]; z=zlib.decompressobj(-15).decompress(b); p=0; o=np.frombuffer(z,'<f4',3,p).astype(float); p+=12; print('origin',o)
for m in range(14):
    k=z[p]; p+=1
    if k==0: continue
    n=s=0
    while True:
        c=z[p]; p+=1; n|=(c&127)<<s; s+=7
        if not c&128: break
    nm=z[p:p+n].decode('utf-8','replace'); p+=n; nv,=struct.unpack_from('<i',z,p); p+=4; u=z[p]!=0; p+=1; v=np.frombuffer(z,'<f4',3*nv,p).reshape(-1,3)+o; p+=12*nv; col=None
    for q,sz in enumerate((12,16,4)):
        f=z[p]; p+=1
        if f:
            if q==2: col=np.frombuffer(z,'u1',4*nv,p).reshape(-1,4)
            p+=sz*nv
    for c in range(4): dm=z[p]; p+=1; p+=4*dm*nv
    ns,=struct.unpack_from('<i',z,p); p+=4
    for k in range(ns):
        ni,=struct.unpack_from('<i',z,p); p+=4; ix=np.frombuffer(z,'<u4' if u else '<u2',ni,p); p+=ni*(4 if u else 2); t=v[ix].reshape(-1,3,3); mid=t.mean(1); w=(abs(mid[:,0]-px)<h)&(abs(mid[:,2]-pz)<h)
        if w.any(): print('mesh',m,nm[:30],'sub',k,'tris',int(w.sum()),'y %.3f..%.3f'%(t[w][:,:,1].min(),t[w][:,:,1].max()),'' if col is None else 'colors '+str(np.unique(col[ix].reshape(-1,3,4)[w].reshape(-1,4),axis=0)[:4].tolist()))
    p+=24
