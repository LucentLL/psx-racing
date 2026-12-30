# lawnland.py <in.json> <out.json> [town.json] : grass and leaf litter in a town. Round every house (23 ft), round every lot (10 ft) and on every lawn of the town file the laid land is mown grass, not the forest's red litter,
# and the line between the two is a smooth one, cut exactly, not along the triangles of the land (teeth, sharp corners; 12-29, build 9 from above)
import json,sys,time,numpy as np,shapely,safejson; T0=time.time(); say=lambda *a:print('%.0f s'%(time.time()-T0),*a,flush=True)
from shapely import Polygon,unary_union
d=json.load(open(sys.argv[1])); B=json.load(open(sys.argv[3] if len(sys.argv)>3 else 'main/brock_town.json')); poly=lambda x:Polygon(np.array(x,float).reshape(-1,2)).buffer(0)
house=[poly(b['xz']) for b in B['buildings']]; lots=[shapely.polygons(np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)][:,:,[0,2]]) for p in d['parts'] if p['k']>=30 and p['m'] in('asphalt','gravel') and len(p['t'])]
LOTU=unary_union(shapely.buffer(np.concatenate(lots),.004)); HU=unary_union(house); LW=unary_union([poly(x['xz']) for x in B['open']]); TOWN=unary_union([HU.buffer(24),LOTU.buffer(18),LW.buffer(10)]).buffer(-6); YARD=unary_union([HU.buffer(7),LOTU.buffer(3),LW])
F=[]      # part, faces
for p in d['parts']:
    if p['m'] in('verge','floor') and len(p['t']): V=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t'],int).reshape(-1,3); F.append((p,V,I,shapely.polygons(V[I][:,:,[0,2]])))
U=np.concatenate([np.array(p['u'],float).reshape(-1,2)-V[:,[0,2]] for p,V,_,_ in F]); print('picture place less position: %.3f at most'%np.abs(U).max())
say('outlines'); shapely.prepare(TOWN); GR=unary_union([q for p,_,_,P in F if p['m']=='verge' for q in P[shapely.intersects(TOWN,P)]]).buffer(.004).intersection(TOWN); say('grass so far'); G=GR.union(YARD.intersection(TOWN)); G=G.buffer(1.3).buffer(-2.8).buffer(1.5)
G=unary_union([Polygon(g.exterior,[r for r in g.interiors if Polygon(r).area>60]) for g in getattr(G,'geoms',[G]) if g.geom_type=='Polygon' and g.area>12]); G=G.union(GR.difference(TOWN.buffer(-1.5))).buffer(0); shapely.prepare(G); say('line smoothed'); mv={}; n=c=0; a0=0.
def cutout(V,Ui,w,f,keep):
    r=keep; a3=V[f]; Mi=np.linalg.inv(np.array([a3[1]-a3[0],a3[2]-a3[0]])[:,[0,2]].T); o=[]
    for g in getattr(r,'geoms',[r]):
        if g.geom_type!='Polygon' or g.area<4e-4: continue
        for q in shapely.constrained_delaunay_triangles(g).geoms:
            if q.area<1e-5: continue
            z=np.array(q.exterior.coords)[:3]
            if (z[1,0]-z[0,0])*(z[2,1]-z[0,1])-(z[1,1]-z[0,1])*(z[2,0]-z[0,0])>0: z=z[::-1]
            b=(Mi@(z-a3[0][[0,2]]).T).T; b=np.c_[1-b.sum(1),b]; o.append((b@a3,b@Ui[f],b@w[f]))
    return o
add={}
CT,CG={},{}; from shapely import box
def tile(D,U,x,z):
    k=(int(x//24),int(z//24))
    if k not in D: D[k]=U.intersection(box(k[0]*24-14,k[1]*24-14,k[0]*24+38,k[1]*24+38)); shapely.prepare(D[k])
    return D[k]
def tiles(U):      # a big outline cut into pieces first: each tile then only looks at what is near it
    return U
for p,V,I,P in F:
    grass=p['m']=='verge'; hit=np.flatnonzero(shapely.intersects(TOWN,P)&(~shapely.covers(G,P) if grass else shapely.intersects(G,P))); Ui=np.array(p['u'],float).reshape(-1,2); w=np.array(p['w'],float) if len(p.get('w') or ()) else np.zeros(len(V)); kill=np.zeros(len(I),bool); other='floor' if grass else 'verge'
    for i in hit:
        x_,z_=V[I[i]][:,[0,2]].mean(0); TT_,GG_=(tile(CT,TOWN,x_,z_),tile(CG,G,x_,z_)) if P[i].area<150 else (TOWN,G); inn=P[i] if TT_.covers(P[i]) else P[i].intersection(TT_); wrong=inn.difference(GG_) if grass else inn.intersection(GG_)
        if wrong.area<2e-3 or P[i].area<1e-5: continue
        kill[i]=True; n+=1; a0+=wrong.area; rest=P[i].difference(wrong)
        add.setdefault((p['k'],other),[]).extend(cutout(V,Ui,w,I[i],wrong))
        if rest.area>2e-3: add.setdefault((p['k'],p['m']),[]).extend(cutout(V,Ui,w,I[i],rest)); c+=1
    p['t']=[int(x) for x in I[~kill].ravel()]
ex={(p['k'],p['m']):p for p,_,_,_ in F}
for (k,m),L in add.items():
    if not L: continue
    v=np.concatenate([a for a,_,_ in L]); u=np.concatenate([b for _,b,_ in L]); w=np.concatenate([q for _,_,q in L])
    if (k,m) in ex:
        p=ex[(k,m)]; b0=len(p['v'])//3; hasw=len(p.get('w') or ())>0; p['v']=list(p['v'])+[round(float(x),4) for x in v.ravel()]; p['u']=list(p['u'])+[round(float(x),4) for x in u.ravel()]; p['t']+=list(range(b0,b0+len(v)))
        p['w']=(list(p['w']) if hasw else [0.]*b0)+[round(float(x),4) for x in w]
    else: d['parts'].append(dict(k=k,m=m,v=[round(float(x),4) for x in v.ravel()],u=[round(float(x),4) for x in u.ravel()],t=list(range(len(v))),w=[round(float(x),4) for x in w]))
print('%d faces changed between grass and litter (%.0f m2), %d of them cut at the line; %d new faces'%(n,a0,c,sum(len(L) for L in add.values()))); safejson.save(d,sys.argv[2])
