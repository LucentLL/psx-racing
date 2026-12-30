# uc/chainsee.py PLACEFILE piece,piece,.. [..] : a freeway's chain of pieces: middle of the lanes, yellow line and right edge line from the map's line (m, + = left), at every joint
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']
import streetfile as F; k=F.Kit('D:/Claude Code/scratch_1224/ground/t145/data74')
def rd(f):
    b=open(f,'rb').read(); p=12; R={}
    for _ in range(struct.unpack_from('<i',b,8)[0]):
        e,w,c=struct.unpack_from('<iBH',b,p); p+=7; R[e,w]=np.frombuffer(b,'<f4',2*c,p).reshape(-1,2); p+=8*c
    return R
if __name__=='__main__':
    P=rd(sys.argv[1]); L=lambda e:np.hypot(*np.diff(np.asarray(k.P[e],float),axis=0).T).sum()
    for c in sys.argv[2:]:
        print('chain')
        for e in map(int,c.split(',')):
            a,b=k.E[e][0],k.E[e][1]; n=k.E[e][5]; h=n*1.8288; v=P.get((e,2)); f=[np.interp(t*L(e),v[:,0],v[:,1]) if v is not None else 0. for t in(0,.25,.5,.75,1)]
            print(e,'nodes',a,b,'lanes',n,'len %.0f'%L(e),'cls',k.E[e][2:5],'mid',*['%.2f'%x for x in f],'| yellow %.2f > %.2f'%(f[0]+h,f[4]+h),'right %.2f > %.2f'%(f[0]-h,f[4]-h))
