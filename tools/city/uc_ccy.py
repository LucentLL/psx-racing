# uc/ccy.py TILES : layers in front of every round-corner piece (kind 4) of uc/curbopen3_9i.tsv, 1 to 5 ft before the curb
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
R=[l.split('\t') for l in open('uc/curbopen3_9i.tsv') if l.startswith('UC\t4\t')]; SC={}
def lay(T,K,x,z):
    a,b,c=T[:,0],T[:,1],T[:,2]; d=(b[:,0]-a[:,0])*(c[:,2]-a[:,2])-(b[:,2]-a[:,2])*(c[:,0]-a[:,0]); ok=np.abs(d)>1e-7; d=np.where(ok,d,1)
    u=((x-a[:,0])*(c[:,2]-a[:,2])-(z-a[:,2])*(c[:,0]-a[:,0]))/d; v=((b[:,0]-a[:,0])*(z-a[:,2])-(b[:,2]-a[:,2])*(x-a[:,0]))/d
    m=ok&(u>=-1e-4)&(v>=-1e-4)&(u+v<=1.0001); return sorted((round(float(h),3),int(k)) for h,k in zip((a[:,1]+(b[:,1]-a[:,1])*u+(c[:,1]-a[:,1])*v)[m],K[m]))
for r in (R if __name__=="__main__" else []):
    q=np.array(list(map(float,r[2:10]))).reshape(4,2)
    if 'x0' in r or abs(q[0,0]-6672)>12: continue
    T,C,K,U,X,n=seat.scene([sys.argv[1]],6672.,12187.,20) if not SC else SC['s']; SC['s']=(T,C,K,U,X,n); f=(q[0]-q[3])/np.hypot(*(q[0]-q[3]))
    print(q[0].tolist(),' | '.join('%s'%lay(T,K,*(q[0]+f*a)) for a in(-.15,.25,.75,1.4)))
