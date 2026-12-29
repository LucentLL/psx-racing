# fmap.py ZONE u,v .. ZONE2 : points of one frame in another frame (joints of neighboring places)
import os,sys; A=sys.argv[1:]; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); import paintzones as Z,numpy as np
o,d,n=Z.frame(A[0]); O,D,N=Z.frame(A[-1])
for s in A[1:-1]:
    u,v=map(float,s.split(',')); p=o+d*u+n*v; print(A[0],s,'->',A[-1],'%.2f,%.2f'%((p-O)@D,(p-O)@N))
