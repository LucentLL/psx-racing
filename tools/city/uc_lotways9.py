# uc/lotways.py : which paved areas behind the 27 closed curbs still have a way in. Paved area = survey paving polygons that touch each other (within 2 m); way in = any other mouth, map entrance, lots'-rule way (not in a closed patch), or a street's mouth/paving that touches it.
import sys; sys.argv=[sys.argv[0],'D:/Claude Code/scratch_1224/ground/t145/data91']; sys.path[:0]=['uc','.']; src=open('uc/ruledrives.py').read().split("if __name__")[0]; exec(src)
import shapely; from shapely.geometry import Polygon,Point; from shapely.ops import unary_union; from shapely.strtree import STRtree
Q=[np.array([float(r[a]) for a in('x0','z0','x1','z1','x2','z2','x3','z3')]).reshape(4,2) for r in csv.DictReader(open('uc/shutlist_all.tsv'),delimiter='\t')]; SH=unary_union([Polygon(q).buffer(3) for q in Q])
G=[(i,shapely.make_valid(Polygon(p[1][0],p[1][1:]))) for i,p in enumerate(P) if p[0]==1 and 5200<p[1][0][0][0]<7400 and 11500<p[1][0][0][1]<13900]; g=[x for _,x in G]; T=STRtree(g); par=list(range(len(g)))
def f(i):
    while par[i]!=i: par[i]=par[par[i]]; i=par[i]
    return i
for i,x in enumerate(g):
    for j in T.query(x.buffer(2)):
        if j!=i and x.distance(g[j])<2: par[f(i)]=f(j)
pid={i:k for k,(i,_) in enumerate(G)}; W_=collections.defaultdict(list)
for a in A:
    if not(5200<a[0]<7400 and 11500<a[1]<13900): continue
    p=Point(a[:2])
    if a[2].startswith('survey'):
        k=pid.get(M[a[3]][0]); ks=[k] if k is not None else []
    else: ks=[j for j in T.query(p.buffer(30)) if g[j].distance(p)<30][:1] if 0 else [min(T.query(p.buffer(40)),key=lambda j:g[j].distance(p),default=None)]; ks=[x for x in ks if x is not None]
    for k in ks: W_[f(k)].append((a[2],round(a[0]),round(a[1]),SH.contains(p) or SH.distance(p)<4))
seen={}
for q in Q:
    c=q[:2].mean(0); p=Point(q[2:].mean(0)); k=min(T.query(p.buffer(40)),key=lambda j:g[j].distance(p),default=None)
    if k is None: print(c.round(0),'no surveyed paving within 40 m'); continue
    r=f(k); area=sum(g[i].area for i in range(len(g)) if f(i)==r); o=[w for w in W_[r] if not w[3]]; print(c.round(0),'paved area %d: %.0f m2, %.0f m from the curb;'%(r,area,g[k].distance(p)),'%d ways in stay open'%len(o),'' if o else 'NONE LEFT',[(w[0][:18],w[1],w[2]) for w in o[:2]])
