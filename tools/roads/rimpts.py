# points along the whole outline of the new surfaces (outside and round every opening): one 0.6 in inside, one 1 in outside, one 1 ft outside
import sys,numpy as np,shapely
from edgecheck import load,polys,where
from shapely.ops import unary_union
d,T,M,I=load(sys.argv[1]); U=unary_union(list(polys(T,np.ones(len(T),bool)))).buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2); n=0; L=0
with open(sys.argv[2],'w') as f:
    for b,g in enumerate(getattr(U,'geoms',[U])):
        for k,r in enumerate([g.exterior,*g.interiors]):
            L+=r.length; m=max(3,int(r.length/.25))
            for j in range(m):
                a=(j+.5)*r.length/m; p=np.array(r.interpolate(a).coords[0]); q=np.array(r.interpolate(min(a+.02,r.length)).coords[0]); t=q-p; h=np.hypot(*t)
                if h<1e-6: continue
                o=np.array([t[1],-t[0]])/h
                if U.contains(shapely.Point(*(p+o*.02))): o=-o
                i,e,e2=p-o*.015,p+o*.0254,p+o*.3; f.write('%d.%d %.3f %.3f %.3f %.3f %.3f %.3f %.3f %.3f\n'%(b,k,*p,*i,*e,*e2)); n+=1
print('bodies',len(getattr(U,'geoms',[U])),'outline %.0f m, %d places'%(L,n))
