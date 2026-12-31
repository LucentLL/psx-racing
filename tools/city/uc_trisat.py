# uc/trisat.py TILES x,z .. : the triangles over a point, with their corners in (t,d) of the drive (6672,12187) too
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
P0=np.array((6667.9,12197.1)); U=np.array((.482,-.876)); W=np.array((-.876,-.482)); f=lambda m,w:m[:,0]*w[:,1]-m[:,1]*w[:,0]
for a in sys.argv[2:]:
    q=np.array(list(map(float,a.split(',')))); T,C,K,_,_,n=seat.scene([sys.argv[1]],*q,12); A=T[:,:,[0,2]]; x,y,z=A[:,0]-q,A[:,1]-q,A[:,2]-q; d=f(x,y),f(y,z),f(z,x); I=np.flatnonzero((d[0]>=0)&(d[1]>=0)&(d[2]>=0)|(d[0]<=0)&(d[1]<=0)&(d[2]<=0)); g=q-P0; print(a,'t %.1f d %.1f'%(g@U,g@W))
    for i in I: print('   ',K[i],C[i].round(0).tolist(),' '.join('(%.1f,%.1f y%.2f)'%((p[[0,2]]-P0)@U,(p[[0,2]]-P0)@W,p[1]) for p in T[i]))
