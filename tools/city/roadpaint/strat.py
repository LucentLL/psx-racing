# strat.py BAKETILES FRAME U R : the yellow stripes of the finished tiles near a point of a frame, in the frame's u v
import sys,os; BK,FR,U0,RR=sys.argv[1:5]; U0=float(U0); RR=float(RR); src=open('C:/Users/mcgee/PSXWork/medians145/cs/yelstep.py').read().split('fs=[f for f')[0]; sys.argv=['x',BK]; sys.path.insert(0,'.')
exec(src); import paintzones as Z; o,d,n=Z.frame(FR); p=o+d*U0; S=np.concatenate([stripes(BK+'/t%d_%d.bin'%(X,Z_)) for X in range(int((p[0]-RR)//256),int((p[0]+RR)//256)+1) for Z_ in range(int((p[1]-RR)//256),int((p[1]+RR)//256)+1) if os.path.exists(BK+'/t%d_%d.bin'%(X,Z_))])
A=S[:,[0,2]]-o; B=S[:,[3,5]]-o; a=np.c_[A@d,A@n]; b=np.c_[B@d,B@n]; k=(np.abs(a-[U0,0]).max(1)<RR)|(np.abs(b-[U0,0]).max(1)<RR); q=np.r_[a[k],b[k]]; q=q[np.argsort(q[:,0])]
seen=None
for r in q.round(2):
    if seen is None or abs(r-seen).max()>.05: print('%.2f %.2f'%tuple(r),end=' | '); seen=r
print()
