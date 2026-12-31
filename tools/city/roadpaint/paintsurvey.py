# paintsurvey.py DUMP.pkl OUT.pkl : the county's pavement along the roads of the dump: polygons as they are, and per road and metre where the pavement ends left and right of the through lanes
import sys,pickle,time,collections; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.','C:/Users/mcgee/PSXWork/pc152/trace']; sys.argv=['x']; t0=time.time()
import survey as SV,numpy as np,json; from shapely import ops,geometry as G,prepared
D=pickle.load(open(A[0],'rb')); R=[d for d in D if d['name'].startswith('Albemarle Road') and ('1911' in d['name'] or '5930' in d['name'] or '25518' in d['name'] or ' 2370' in d['name'] or '11512' in d['name'])]
X=np.vstack([d['M'] for d in R]); x0,z0=X.min(0)-60; x1,z1=X.max(0)+60; W='C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg'
Q=SV.load(W,'Impervious_RightOfWay',x0,z0,x1,z1,('subtheme',)); L=G.LineString(R[1]['M'][::20] if len(R[1]['M'])>1000 else X[::20])
near=ops.unary_union([G.LineString(d['M'][::10]).buffer(70) for d in R]); q=prepared.prep(near); Q=[(g,s) for g,s in Q if q.intersects(g)]; print(collections.Counter(s for _,s in Q),round(time.time()-t0,1))
U=ops.unary_union([g for g,s in Q if s=='Edge-of-Pavement']).intersection(near); med=json.load(open('C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/medians.json')); print('pavement',U.geom_type,round(U.area),'m2',round(time.time()-t0,1))
MB=[(m['kind'],G.Polygon(m['ring']).buffer(0)) for m in med];
E_=[d for d in R if d['name']=='Albemarle Road 5930'][0]
for a_,b_ in json.load(open('rd10/strip_fill.json')):   # a gap the photo does not have: both ends joined
    c_=G.LineString([E_['M'][a_],E_['M'][b_]]).buffer(16,cap_style=2); q_=[p.intersection(c_) for _,p in MB if p.intersects(c_) and p.intersection(c_).area>.5]; print('joined',a_,b_,len(q_),[round(x.area,1) for x in q_]); MB.append(('concrete',ops.unary_union(q_).convex_hull))
import os
if os.path.exists('tmp/eye_med.json'):   # the stretch the coordinator traced: his medians and islands stand there instead
    e_=json.load(open('tmp/eye_med.json')); bd=G.Polygon(e_['band']).buffer(0); n_=sum(p.intersects(bd) for _,p in MB); MB=[(k,p.difference(bd)) for k,p in MB]; MB=[(k,p) for k,p in MB if p.area>.05]+[(k,G.Polygon(r).buffer(0)) for k,r in e_['med']]; print('traced stretch: cut',n_,'put',len(e_['med']))
PL=[G.Polygon(r).buffer(0) for m in med for r in (m.get('planted') or [])]; PL=[p.difference(bd) for p in PL] if os.path.exists('tmp/eye_med.json') else PL; Um=U.difference(ops.unary_union([p for _,p in MB])); pickle.dump(dict(U=U,Um=Um,side=[g for g,s in Q if s=='Sidewalk'],med=MB,raw=med,planted=PL),open(A[1],'wb')); 
geo=[g for g in getattr(Um,'geoms',[Um])]; from shapely.strtree import STRtree
# small squares, so that a ray meets few points
S=100.; cells={}
def cell(p):
    k=(int(p[0]//S),int(p[1]//S))
    if k not in cells: cells[k]=Um.intersection(G.box(k[0]*S-45,k[1]*S-45,k[0]*S+S+45,k[1]*S+S+45))
    return cells[k]
out={}
for d in R:
    n=len(d['g']); c=d['r0']-(d['p0']+np.array(d['nT'])/2.)*d['w']; yl=np.full(n,np.nan); yr=np.full(n,np.nan); y2=np.full((n,2),np.nan)
    for j in range(n):
        if not np.isfinite(c[j]): continue
        M,N=d['M'][j],d['N'][j]; a=c[j]-26; b=c[j]+30; ln=G.LineString([M+N*a,M+N*b]); I=ln.intersection(cell(M+N*c[j])); 
        V=sorted(sorted(float((np.array(p)-M)@N) for p in(s.coords[0],s.coords[-1])) for s in getattr(I,'geoms',[I]) if s.geom_type=='LineString' and not s.is_empty)
        for q,y in enumerate(V):
            if y[0]<=c[j]<=y[1]:
                yr[j],yl[j]=y
                if q+1<len(V) and V[q+1][0]-y[1]<5: y2[j]=V[q+1]   # what is paved behind a narrow island
    out[d['name']]=(yl,yr,y2); print(d['name'],n,'without pavement under it',int(np.isnan(yl).sum()),round(time.time()-t0,1),flush=True)
z=pickle.load(open(A[1],'rb')); z['cut']=out; pickle.dump(z,open(A[1],'wb'))
