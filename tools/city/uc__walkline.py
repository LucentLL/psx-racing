# uc/_walkline.py TILES tiles s0 s1 step y0 y1 : the walk (concrete) across a side: from..to in meters from the curb line
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow
A=sys.argv; TL=[seat.tile(A[1]+'/'+t+'.bin') for t in A[2].split(',')]; Q=[]
for M,sl in TL:
    for i in (0,1,3,10):
        if M[i] is None: continue
        T,S=M[i][0].astype(float),np.array(M[i][1]); P=T[:,:,[0,2]]; n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); k=(n[:,1]>.5*np.linalg.norm(n,axis=1))&((i>0)|(S>0)); Q.append((P[k],np.full(k.sum(),i),np.array(sl[1])[S[k]] if i==1 else S[k]))
P=np.concatenate([q[0] for q in Q]); K=np.concatenate([q[1] for q in Q]); V=np.concatenate([q[2] for q in Q]); s0,s1,st,y0,y1=map(float,A[3:8]); lo,hi=P.min(1),P.max(1)
for s in np.arange(s0,s1,st):
    r=[]
    for y in np.arange(y0,y1,.1 if y1>y0 else -.1):
        q=ow.xy((s,y))[0]; c=np.flatnonzero((lo<=q).all(1)&(hi>=q).all(1)); p=P[c]; f=lambda a,b:(b[:,0]-a[:,0])*(q[1]-a[:,1])-(b[:,1]-a[:,1])*(q[0]-a[:,0]); u,v,w=f(p[:,0],p[:,1]),f(p[:,1],p[:,2]),f(p[:,2],p[:,0]); k=((u>=0)&(v>=0)&(w>=0))|((u<=0)&(v<=0)&(w<=0)); r.append(''.join(sorted({str(int(V[j])) if K[j]==0 else 'r' if K[j]==1 else 's' if K[j]==10 else 'k' for j in c[k]})) or '.')
    o=[]; 
    for i,x in enumerate(r):
        if not o or o[-1][0]!=x: o.append([x,y0+i*(.1 if y1>y0 else -.1)])
    print(int(s),' '.join('%s%.1f'%(a,b) for a,b in o))
