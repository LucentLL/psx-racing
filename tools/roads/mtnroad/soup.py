import numpy as np,shapely,re
from shapely.strtree import STRtree
def read(f='ground_b12.txt'):
    G={}; m=None; s=None
    for l in open(f):
        if l[0]=='M': m=l[2:].strip()
        elif l[0]=='S': s=l[2:].strip(); cur=G.setdefault((m,s),[])
        else: cur.append([float(x) for x in l.split()])
    return {k:np.array(v).reshape(-1,3,3) for k,v in G.items() if v}
def up(T): a=T; return ((a[:,1,0]-a[:,0,0])*(a[:,2,2]-a[:,0,2])-(a[:,2,0]-a[:,0,0])*(a[:,1,2]-a[:,0,2]))<-1e-9
class Top:
    """the uppermost surface over a point, and which triangle it is"""
    def __init__(s,T): s.T=T; s.tr=STRtree(shapely.polygons(T[:,:,[0,2]]))
    def at(s,P,eps=1e-4):
        P=np.asarray(P,float).reshape(-1,2); y=np.full(len(P),-1e9); j=np.full(len(P),-1)
        a,b=s.tr.query(shapely.points(P).tolist() if False else shapely.buffer(shapely.points(P),eps,quad_segs=1)); T=s.T[b]; X=P[a]
        A,B,C=T[:,0],T[:,1],T[:,2]; d=(B[:,0]-A[:,0])*(C[:,2]-A[:,2])-(C[:,0]-A[:,0])*(B[:,2]-A[:,2]); ok=np.abs(d)>1e-10; d=np.where(ok,d,1)
        u=((X[:,0]-A[:,0])*(C[:,2]-A[:,2])-(C[:,0]-A[:,0])*(X[:,1]-A[:,2]))/d; w=((B[:,0]-A[:,0])*(X[:,1]-A[:,2])-(X[:,0]-A[:,0])*(B[:,2]-A[:,2]))/d; t=2e-3; ok&=(u>=-t)&(w>=-t)&(u+w<=1+t)
        h=A[:,1]+u*(B[:,1]-A[:,1])+w*(C[:,1]-A[:,1]); a,b,h=a[ok],b[ok],h[ok]; o=np.lexsort((h,a)); a,b,h=a[o],b[o],h[o]; last=np.r_[a[1:]!=a[:-1],True] if len(a) else np.zeros(0,bool); y[a[last]]=h[last]; j[a[last]]=b[last]; return y,j
