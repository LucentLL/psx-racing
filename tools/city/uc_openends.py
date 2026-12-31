# uc/openends.py DATA TILES "name:x,z" .. : how far an open end lies from the race road, and from how much of the race route it can be seen (eye 1.2 m up, end 0.3 m over its pavement, against the drawn ground, streets and buildings of TILES; trees are not counted)
import os,sys,numpy as np; EYE=float(os.environ.get('EYE','1.2')); sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
L=np.load('uc/lap_c7.npy'); L=np.vstack([L,L[:1]]); c=np.r_[0,np.cumsum(np.hypot(*np.diff(L,axis=0).T))]; s=np.arange(0,c[-1],8.); R=np.c_[np.interp(s,c,L[:,0]),np.interp(s,c,L[:,1])]
def hit(o,d,A,B,C):
    e1,e2=B-A,C-A; h=np.cross(d,e2); a=(e1*h).sum(1); ok=np.abs(a)>1e-9; f=np.where(ok,1/np.where(ok,a,1),0); q=o-A; u=f*(q*h).sum(1); r=np.cross(q,e1); v=f*(r@d); t=f*(e2*r).sum(1); return (ok&(u>=0)&(v>=0)&(u+v<=1)&(t>.002)&(t<.99)).any()
for a in sys.argv[3:]:
    n,p=a.split(':'); x,z=map(float,p.split(',')); d=np.hypot(R[:,0]-x,R[:,1]-z); near=np.flatnonzero(d<260); T,_,K,_,_,_=seat.scene([sys.argv[2]],x,z,270); k=(K!=6)&(K!=20)&(K!=21)&(K!=8); T,K=T[k],K[k]; y=seat.ground_y(T,K,x,z); see=[]
    for i in near:
        e=R[i]; ey=seat.ground_y(T,K,*e)
        if ey is None or not np.isfinite(ey): continue
        o=np.array([e[0],ey+EYE,e[1]]); q=np.array([x,y+.15,z]); lo,hi=np.minimum(o,q),np.maximum(o,q); m=((T.max(1)>=lo)&(T.min(1)<=hi)).all(1)
        if not hit(o,q-o,T[m,0],T[m,1],T[m,2]): see.append(d[i]); os.environ.get('SHOW') and print('   ',n,R[i].round(0).tolist(),'%.0f ft'%(d[i]/.3048))
    print('%s: %.0f ft from the race route; seen from %d of %d places within 850 ft%s'%(n,d.min()/.3048,len(see),len(near),'' if not see else ', nearest %.0f ft, farthest %.0f ft'%(min(see)/.3048,max(see)/.3048)))
