# uc/layisl.py DATA LOG.json RINGS_IN.json RINGS_OUT.json LIST.tsv : the raised dividers in the laid streets = the holes in the county's surveyed pavement that lie inside such a street; for the outline solver (rows stand across them) and for MEDIANS (piece, from, to, ring)
import sys,json,numpy as np,shapely; sys.path[:0]=['uc','.',r'D:\Claude Code\wt\ground\tools\city']; import streetfile as F,county_pavement as cp; from shapely.geometry import LineString,Point,Polygon; from shapely.ops import unary_union
k=F.Kit(sys.argv[1]); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); R=json.load(open(sys.argv[3])); n0=len(R); O=[]; print(R[0].keys(),R[0].get('kind'))
for v in json.load(open(sys.argv[2])):
    for e in ([v['piece']] if 'piece' in v else []):
        l=LineString(k.P[e]); hd,kn=k.lrec(k.lane['laneplan_read'][0][e],k.L(e)); w=max(3.,float(np.median(kn[1][:,:2]))/100); b=l.buffer(w,cap_style='flat'); pv=unary_union([shapely.make_valid(g) for a,_,g in G.query(*l.buffer(60).bounds) if a=='Edge-of-Pavement']).buffer(.03,quad_segs=1)
        for q in getattr(pv,'geoms',[pv]):
            for h in q.interiors:
                p=Polygon(h).buffer(0)
                if p.area<3 or p.area>4000 or p.intersection(b).area<.7*p.area: continue
                s=[l.project(Point(c)) for c in p.exterior.coords]; mw=p.area/(max(s)-min(s)+1e-6); R.append(dict(ring=[list(map(float,c)) for c in p.exterior.coords[:-1]],kind='raised',sheet=1,src='county survey, laid street')); O.append((e,v['order'],v['name'],'%.1f'%min(s),'%.1f'%max(s),'%.1f'%mw,'%.0f'%p.area,';'.join('%.2f,%.2f'%c[:2] for c in p.exterior.coords[:-1])))
# the main road's median beside the crossing: what lies between its two roadways and is not paved; the solver fills it, so that a nose does not cut a row's corner. Not in the list for MEDIANS: he has the main road
M=0; LN=[LineString(p) for p in k.P]; T=shapely.STRtree(LN)
for v in json.load(open(sys.argv[2])):
    if 'piece' not in v: continue
    n=v['near'] if isinstance(v['near'],int) else v['near'][0]; p=Point(k.N[n][:2]); I=[int(i) for i in T.query(p.buffer(80)) if k.E[int(i)][4]&2 and k.E[int(i)][3]>=2 and LN[int(i)].distance(p)<60]
    a=[i for i in I if n in k.E[i][:2]]
    if not a: continue
    nm=k.E[max(a,key=lambda i:k.E[i][3])][2]; I=[i for i in I if k.E[i][2]==nm]; sm=np.concatenate([[tuple(LN[i].interpolate(x).coords[0])+(i,) for x in np.arange(0,LN[i].length,2.)] for i in I]); u=lambda i:(lambda d:d/np.hypot(*d))(k.P[i][-1]-k.P[i][0]); q=[]
    for x,z,i in sm:
        if np.hypot(x-k.N[n][0],z-k.N[n][1])>70: continue
        c=[(LN[j].distance(Point(x,z)),j) for j in I if u(j)@u(int(i))<-.7]
        if c and 5<min(c)[0]<40: j=min(c)[1]; y=np.array(LN[j].interpolate(LN[j].project(Point(x,z))).coords[0]); q.append(LineString([(x,z),y]).buffer(1.2,cap_style='flat'))
    if not q: continue
    pv=unary_union([shapely.make_valid(g) for a_,_,g in G.query(*p.buffer(90).bounds) if a_=='Edge-of-Pavement']); w=unary_union(q).difference(pv).buffer(-.2).buffer(.2)
    for y in getattr(w,'geoms',[w]):
        if y.geom_type=='Polygon' and y.area>3: R.append(dict(ring=[list(map(float,c)) for c in y.exterior.coords[:-1]],kind='raised',src='main road, solver only')); M+=1
print(M,'median bits of the main road for the solver'); json.dump(R,open(sys.argv[4],'w')); open(sys.argv[5],'w',encoding='utf-8').write('piece\torder\tstreet\tfrom_m\tto_m\tmean_width_m\tarea_sq_m\tring_x,z\n'+''.join('\t'.join(map(str,o))+'\n' for o in O)); print(len(O),'dividers'); [print(o[:7]) for o in O]
