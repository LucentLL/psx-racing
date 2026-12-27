# exact check of the traced road's drawn surfaces, no raster: every gap between them of 1 in or more, whole mile, both edges, every island;
# and every place where two of them meet in plan but not in height (a crack one can look into).   edgecheck.py <brock_wide.json>
import json,sys,numpy as np,shapely
from shapely.ops import unary_union
from shapely.strtree import STRtree
IN=0.0254
def load(f):
    d=json.load(open(f)); T=[];M=[];I=[]
    for n,p in enumerate(d['parts']):
        if p['m'] in ('ramp','white','yellow'): continue
        v=np.array(p['v'],float).reshape(-1,3); t=np.array(p['t']).reshape(-1,3); T.append(v[t]); M+=[p['m']]*len(t); I+=[(n,j) for j in range(len(t))]
    return d,np.concatenate(T),np.array(M),I
def where(X,Z,wp=json.load(open('C:/Users/mcgee/PSXWork/mtnroads/wp.json'))):
    s=min(range(1935,2364),key=lambda k:(wp[k][0]-X)**2+(wp[k][2]-Z)**2); tx,tz=wp[s+1][0]-wp[s-1][0],wp[s+1][2]-wp[s-1][2]; L=(tx*tx+tz*tz)**.5
    return s*4,((X-wp[s][0])*tz-(Z-wp[s][2])*tx)/L
def polys(T,k): g=shapely.polygons(T[k][:,:,[0,2]]); return g[shapely.area(g)>1e-9]
def gaps(T,M,least=IN,reach=.6):
    """narrow openings (up to 2*reach wide) in the union of all surfaces; what is left after taking away all that is thinner than `least`"""
    U=unary_union(list(polys(T,np.ones(len(T),bool)))).buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2)
    C=U.buffer(reach,join_style=1,quad_segs=6).buffer(-reach,join_style=1,quad_segs=6); D=C.difference(U)
    O=D.buffer(-least/2).buffer(least/2*1.02).intersection(D); return U,D,[g for g in getattr(O,'geoms',[O]) if g.area>1e-5 and g.geom_type=='Polygon']
if __name__=='__main__':
    d,T,M,I=load(sys.argv[1]); U,D,G=gaps(T,M); kinds={m:unary_union(list(polys(T,M==m))) for m in sorted(set(M))}
    print('surfaces',len(T),'| gaps of 1 in or more:',len(G)); road=0
    for g in sorted(G,key=lambda g:where(*g.centroid.coords[0])[0]):
        c=g.centroid.coords[0]; s,l=where(*c); near=[m for m,k in kinds.items() if k.distance(g)<.01]; r=shapely.minimum_rotated_rectangle(g).exterior.coords; a=sorted((np.hypot(r[1][0]-r[0][0],r[1][1]-r[0][1]),np.hypot(r[2][0]-r[1][0],r[2][1]-r[1][1])))
        rw=[m for m in near if m in ('asphalt','gutter')]; road+=bool(rw); w=2*shapely.maximum_inscribed_circle(g).length
        print('%s %5d m %+6.1f m: %.4f m2, %.2f m long, %.1f in wide, beside %s'%('ROAD' if rw else '    ',s,l,g.area,a[1],w/IN,' '.join(near)))
    between=[g for g in G if kinds['asphalt'].distance(g)<.002 and kinds['gutter'].distance(g)<.002]; print('beside pavement or gutter:',road,'| between pavement and gutter:',len(between))
    out=[]; 
    for g in G: q=g.representative_point(); out.append(('gap',q.x,q.y,None))
    # heights: along the outline of the pavement, what lies 1 cm outside against the pavement 1 cm inside
    tr=STRtree(shapely.polygons(T[:,:,[0,2]]))
    def top(x,z,no=()):
        b=-1e9;n=None
        for j in tr.query(shapely.Point(x,z)):
            q=T[j]; det=(q[1,0]-q[0,0])*(q[2,2]-q[0,2])-(q[2,0]-q[0,0])*(q[1,2]-q[0,2])
            if abs(det)<1e-9 or M[j] in no: continue
            u=((x-q[0,0])*(q[2,2]-q[0,2])-(q[2,0]-q[0,0])*(z-q[0,2]))/det; w=((q[1,0]-q[0,0])*(z-q[0,2])-(x-q[0,0])*(q[1,2]-q[0,2]))/det
            if u>=-1e-5 and w>=-1e-5 and u+w<=1.00001:
                y=q[0,1]+u*(q[1,1]-q[0,1])+w*(q[2,1]-q[0,1])
                if y>b: b,n=y,M[j]
        return b,n
    A=kinds['asphalt'].buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2); n=0; bad=[]; nothing=0; worst=0
    for g in getattr(A,'geoms',[A]):
        for ring in [g.exterior,*g.interiors]:
            for a in np.arange(.05,ring.length,.1):
                p=np.array(ring.interpolate(a).coords[0]); q=np.array(ring.interpolate(min(a+.01,ring.length)).coords[0]); t=q-p; L=np.hypot(*t)
                if L<1e-6: continue
                o=np.array([t[1],-t[0]])/L*.012
                if A.contains(shapely.Point(*(p+o))): o=-o
                i=top(*(p-o)); e=top(*(p+o)); n+=1
                if e[1] is None: nothing+=1; e2=p+o/.012*.0254; out.append(('edge',e2[0],e2[1],i[0])); continue
                if i[1] is None: continue
                h=e[0]-i[0]; 
                if e[1] in ('gutter','asphalt','concrete'): worst=max(worst,abs(h))
                if abs(h)>IN and e[1] in ('gutter','asphalt'): bad.append((where(*p),round(h/IN,1),e[1]))
    print('pavement outline looked at every 4 in: %d points; nothing beside it at %d; pavement to gutter apart in height by more than 1 in at %d, most %.2f in'%(n,nothing,len(bad),worst/IN),bad[:8])
    # for the built scene (MtnBoxRun.Under): the middle of every gap, and 1 in outside the pavement wherever the file has nothing beside it
    if len(sys.argv)>2:
        with open(sys.argv[2],'w') as f:
            for k,x,z,h in out: s,l=where(x,z); f.write('%s %d %.1f %s\nP %.3f %.3f\n'%(k,s,l,'-' if h is None else '%.3f'%h,x,z))
        print('points for the built scene',len(out))
