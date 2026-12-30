# stripat.py TILEDIR FRAME U V [half] : the yellow stripes round a place, in the frame
import sys,os; A=sys.argv[1:]; sys.path.insert(0,'.'); SRC=open('C:/Users/mcgee/PSXWork/medians145/cs/yelstep.py').read().split('\nfs=[')[0]; sys.argv=['x',A[0]]; exec(SRC); sys.argv=['x']
import paintzones as Z
O,d,n=Z.frame(A[1]); u0,v0=float(A[2]),float(A[3]); h=float(A[4]) if len(A)>4 else 4; p=O+d*u0+n*v0; Q=[]
for X in range(int((p[0]-h)//256),int((p[0]+h)//256)+1):
    for Y in range(int((p[1]-h)//256),int((p[1]+h)//256)+1):
        f='%s/t%d_%d.bin'%(A[0],X,Y)
        if os.path.exists(f): S=stripes(f); a=S[:,[0,2]]-O; b=S[:,[3,5]]-O; Q+=[sorted([(x@d,x@n),(y@d,y@n)]) for x,y in zip(a,b) if min(abs(x@d-u0),abs(y@d-u0))<h and abs(x@n-v0)<1.6]
for q in sorted(Q): print('u %.2f v %.3f  ->  u %.2f v %.3f'%(*q[0],*q[1]))
