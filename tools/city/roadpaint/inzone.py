# inzone.py ZONE V : along the axis of a frame (at side offset V) every 1 m: inside which other places' road areas it lies
import os,sys; A=sys.argv[1:]; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); sys.path.insert(0,'.')
import numpy as np,paintzones as Z
def inp(P,Q):
    I=np.zeros(len(Q),bool); a=P; b=np.roll(P,-1,0)
    for (x1,y1),(x2,y2) in zip(a,b): I^=((y1>Q[:,1])!=(y2>Q[:,1]))&(Q[:,0]<(x2-x1)*(Q[:,1]-y1)/((y2-y1) or 1e-9)+x1)
    return I
O,d,n=Z.frame(A[0]); V=float(A[1]) if len(A)>1 else 0.; u=np.arange(-105,105.5,.5); Q=O+d*u[:,None]+n*V; F=Z.ZONES[A[0]]['file']
for z,q in Z.ZONES.items():
    if q['file']==F or np.hypot(*(np.array(q['at'])-O))>320: continue
    o,dd,nn=Z.frame(z)
    for r in q['road']:
        r=np.array(r,float); P=np.r_[r[:,[0,1]],r[::-1][:,[0,2]]]; W=o+dd*P[:,:1]+nn*P[:,1:]; I=inp(W,Q)
        if I.any(): print(A[0],'v %.1f'%V,'inside',z,'u %.1f .. %.1f'%(u[I].min(),u[I].max()))
