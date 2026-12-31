# uc/asph.py : asphalt(T,x,z,R) -> shapely polygon of the driving surface of the finished tiles around a place (as drawn, seen from above)
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
from shapely.geometry import Polygon,box; from shapely.ops import unary_union; from shapely.strtree import STRtree
def asphalt(T,x,z,R,mats=(1,)):
    V,C,M,U,X,nn=seat.scene([T],x,z,R+4); A=V[np.isin(M,mats)][:,:,[0,2]]; a=np.abs((A[:,1,0]-A[:,0,0])*(A[:,2,1]-A[:,0,1])-(A[:,1,1]-A[:,0,1])*(A[:,2,0]-A[:,0,0])); A=A[a>1e-4]
    return unary_union([Polygon(t).buffer(.012,join_style=2) for t in A]).buffer(-.012,join_style=2).intersection(box(x-R,z-R,x+R,z+R))
