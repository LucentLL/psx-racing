# walkends.py <file.json> : where a raised walk stops with a square end (a step for a wheelchair; the photos show lowered ends at mouths): every boundary edge of walk+ramp, 1 to 4 m long, square to the walk
import json,sys,numpy as np,shapely
d=json.load(open(sys.argv[1])); W=np.load('waypoints.npy')[:,[0,2]]; G=[]
def tri(p): V=np.array(p['v'],float).reshape(-1,3); return V[np.array(p['t'],int).reshape(-1,3)]
def ends():
    T=np.concatenate([tri(p) for p in d['parts'] if p['m'] in('walk','ramp','curb') and len(p['t'])]); U=shapely.union_all(shapely.buffer(shapely.polygons(T[:,:,[0,2]]),.012,quad_segs=1)).buffer(-.012,quad_segs=1); o=[]
    TW=np.concatenate([tri(p) for p in d['parts'] if p['m']=='walk' and len(p['t'])]); WU=shapely.union_all(shapely.buffer(shapely.polygons(TW[:,:,[0,2]]),.012))
    for g in getattr(U,'geoms',[U]):
        if g.geom_type!='Polygon' or g.area<6: continue
        for R in[g.exterior,*g.interiors]:
            RL=shapely.LineString(R.coords); c=np.array(R.simplify(.3).coords)[:-1]; n=len(c)
            for i in range(n):
                a,b=c[i],c[(i+1)%n]; L=float(np.hypot(*(b-a))); 
                if not .9<L<4.5: continue
                e=(b-a)/L; r0=np.array([e[1],-e[0]]); la,lb=RL.project(shapely.Point(a)),RL.project(shapely.Point(b)); at=lambda x:np.array(RL.interpolate(x%RL.length).coords[0]); fw=1 if (lb-la)%RL.length<RL.length/2 else -1
                P1=at(la-fw*1.7)-a; P2=at(lb+fw*1.7)-b; s1,s2=P1@r0,P2@r0
                if s1*s2<=0 or min(abs(s1),abs(s2))<1.15 or abs(P1@e)>1.1 or abs(P2@e)>1.1: continue      # both sides run away from the end, the same way
                f1,f2=-P1/np.hypot(*P1),P2/np.hypot(*P2)
                m=(a+b)/2; 
                if WU.distance(shapely.Point(m))>.5: continue
                o.append((m,e,L,(f2-f1)/np.hypot(*(f2-f1))))
    return o,TW
if __name__=='__main__':
    E,_=ends()
    for m,e,L,r in sorted(E,key=lambda x:int(np.hypot(*(W-x[0]).T).argmin())):
        i=int(np.hypot(*(W-m).T).argmin()); t=W[min(i+1,len(W)-1)]-W[max(i-1,0)]; t=t/np.hypot(*t); k=m-W[i]; print('%d m %+.1f  %.1f m wide'%(i*4+k@t,k@np.array([t[1],-t[0]]),L),end='; ')
    print(len(E),'square ends')
