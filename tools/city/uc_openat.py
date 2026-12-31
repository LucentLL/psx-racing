# uc/openat.py DATA s0 s1 [y] : entries of the curb openings (charlotte_curbopen.bytes) along the traced road
import sys,struct,numpy as np; sys.path[:0]=['uc','.']; import ow
b=open(sys.argv[1]+'/Assets/PSXRacing/Resources/charlotte_curbopen.bytes','rb').read(); n,=struct.unpack_from('<i',b,8); Q=np.frombuffer(b,'<f4',8*n,12).reshape(n,4,2); K=np.frombuffer(b,'u1',-1,12+32*n); s0,s1=map(float,sys.argv[2:4]); m=float(sys.argv[4]) if len(sys.argv)>4 else 25
P=ow.sy(Q.reshape(-1,2).astype(float)).reshape(n,4,2)
for i in np.argsort(P[:,0,0]):
    c=P[i].mean(0)
    if np.isfinite(c).all() and s0<c[0]<s1 and abs(c[1])<m: print(i,'kind',K[i] if i<len(K) else 0,'S' if c[1]<0 else 'N','%.0f'%c[0],[tuple(round(float(v),1) for v in q) for q in P[i]])
