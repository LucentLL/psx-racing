# uc/hgrid.py TILES X0 Z0 X1 Z1 STEP : height of the top surface (cm over the lowest one shown) and its slot letter on a grid, north up
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from ccy import lay
x0,z0,x1,z1,st=map(float,sys.argv[2:7]); T,C,K,U,X,n=seat.scene([sys.argv[1]],(x0+x1)/2,(z0+z1)/2,max(x1-x0,z1-z0)); K=np.array(K); L='abcdefghijklmnopqrstuvwxyz'
A=T[:,:,[0,2]]; k=(A.min(1)<=(x1,z1)).all(1)&(A.max(1)>=(x0,z0)).all(1); T,K=T[k],K[k]
G=[[(lay(T,K,x,z) or [(np.nan,0)])[-1] for x in np.arange(x0,x1+.01,st)] for z in np.arange(z1,z0-.01,-st)]; b=np.nanmin([g[0] for r in G for g in r]); print('base',b)
print('       '+' '.join('%4.0f '%((x)%1000) for x in np.arange(x0,x1+.01,st)))
for z,r in zip(np.arange(z1,z0-.01,-st),G): print('%7.1f'%z,' '.join('%4.0f%s'%((g[0]-b)*100,L[g[1]%26]) for g in r))
