# lines and edges as lateral distances from the lap's own line, every 10 m (map metres)
from regions import *
import shapely
from shapely.geometry import LineString
def hits(geom,s,vmax=40):
    P=S.at(s); r=S.right(s); L=LineString([P-r*vmax,P+r*vmax]); x=geom.intersection(L); o=[]
    for g in getattr(x,'geoms',[x]):
        if g.is_empty: continue
        c=np.array(g.coords); o+=[float((c[0]-P)@r)] if g.geom_type=='Point' else [float((c[0]-P)@r),float((c[-1]-P)@r)]
    return sorted(round(v,1) for v in o)
if __name__=='__main__':
    for s in list(range(7760,7960,8))+list(range(7960,9424,40))+[9400,9410,9418]:
        pv=hits(PAVE,s); print(s,'pave',pv,'| lines',sorted(sum([[(c[0]+('' if d is None else '-')+'%.1f'%v) for v in hits(LineString(M(p)),s,30)] for c,w,d,p in LINES],[]),key=lambda t:float(t.lstrip('wy-') if t[1]!='-' or t[2]!='-' else t[2:])))
