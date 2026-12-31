# uc/medfill.py DATA RINGS_IN.json RINGS_OUT.json STREET : the unpaved median beside every crossing of a divided main road, filled in for the outline solver (a nose then cuts no row's corner); prints the crossings as n1+n2 groups
import sys,json,collections,numpy as np,shapely; sys.path[:0]=['uc','.',r'D:\Claude Code\wt\ground\tools\city']; import streetfile as F,county_pavement as cp; from shapely.geometry import LineString,Point; from shapely.ops import unary_union
k=F.Kit(sys.argv[1]); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); R=json.load(open(sys.argv[2])); S=sys.argv[4]; LN=[LineString(p) for p in k.P]; T=shapely.STRtree(LN); use=collections.defaultdict(list)
for i,e in enumerate(k.E): use[e[0]].append(i); use[e[1]].append(i)
X=[n for n in use if len(use[n])>2 and any(k.names[k.E[i][2]]==S and k.E[i][3]>=2 for i in use[n])]; M=0
for n in X:
    p=Point(k.N[n][:2]); I=[int(i) for i in T.query(p.buffer(80)) if k.E[int(i)][4]&2 and k.names[k.E[int(i)][2]]==S and LN[int(i)].distance(p)<60]
    if not I: continue
    u={i:(lambda d:d/(np.hypot(*d)+1e-9))(k.P[i][-1]-k.P[i][0]) for i in I}; q=[]
    for i in I:
        for x in np.arange(0,LN[i].length,2.):
            c0=np.array(LN[i].interpolate(x).coords[0])
            if np.hypot(*(c0-k.N[n][:2]))>70: continue
            c=[(LN[j].distance(Point(c0)),j) for j in I if u[j]@u[i]<-.7]
            if c and 5<min(c)[0]<40: j=min(c)[1]; y=np.array(LN[j].interpolate(LN[j].project(Point(c0))).coords[0]); q.append(LineString([c0,y]).buffer(1.2,cap_style='flat'))
    if not q: continue
    pv=unary_union([shapely.make_valid(g) for a_,_,g in G.query(*p.buffer(90).bounds) if a_=='Edge-of-Pavement']); w=unary_union(q).difference(pv).buffer(-.2).buffer(.2)
    for y in getattr(w,'geoms',[w]):
        if y.geom_type=='Polygon' and y.area>3: R.append(dict(ring=[list(map(float,c)) for c in y.exterior.coords[:-1]],kind='raised',src='main road, solver only')); M+=1
json.dump(R,open(sys.argv[3],'w')); print(M,'median bits',len(X),'crossings',file=sys.stderr)
# near and far roadway together: crossings joined by a street of another name shorter than 45 m, or by a bit of the street itself shorter than 6 m
P={n:n for n in X}
def r_(a):
    while P[a]!=a: a=P[a]
    return a
for i,e in enumerate(k.E):
    if e[0] in P and e[1] in P and (LN[i].length<45 and k.names[e[2]]!=S or LN[i].length<12): P[r_(e[0])]=r_(e[1])
g=collections.defaultdict(list); [g[r_(n)].append(n) for n in X]; print(','.join('+'.join(map(str,sorted(v))) for v in g.values()))
