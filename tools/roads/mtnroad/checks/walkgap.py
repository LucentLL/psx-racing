# walkgap.py <file.json> <waypoints.npy> [out.json] : slivers of grass narrower than 9 in between two hard surfaces (curb | walk, drive | walk ...). No such strip exists on any photo; the game draws it as a dashed line (12-29, 7,880 m of Blowing Rock: 2 to 3 in).
# Found by closing the plan of all hard surfaces by 4.5 in. FAIL = more than 2 m of such slivers. With an output file each sliver is laid with the walk's own texture (else the surface it touches most), heights from its two neighbours.
import sys,json,numpy as np,shapely,soup,safejson; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); wp=np.load(sys.argv[2]); K=cKDTree(wp[:,[0,2]]); HARD=('asphalt','gutter','curb','walk','ramp','concrete'); GAP=.115
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int)].reshape(-1,3,3); PL={}
for m in HARD:
    t=[tri(p) for p in d['parts'] if p['m']==m and len(p['t'])]
    if t: t=np.concatenate(t); t=t[soup.up(t)]; PL[m]=(t,shapely.union_all(shapely.buffer(shapely.polygons(t[:,:,[0,2]]),.003,join_style='mitre')))
U=shapely.union_all([g for t,g in PL.values()]); C=shapely.buffer(shapely.buffer(U,GAP,join_style='mitre',mitre_limit=2.),-GAP-.002,join_style='mitre',mitre_limit=2.).difference(U)
LAND=shapely.union_all([shapely.make_valid(g) for p in d['parts'] if p['m'] in('verge','floor','median') and len(p['t']) for g in shapely.polygons(tri(p)[:,:,[0,2]])]); shapely.prepare(LAND)
G=[g for g in getattr(C,'geoms',[C]) if g.geom_type=='Polygon' and g.area>.004]; bad=[]
for g in G:
    n=[m for m,(t,u) in PL.items() if u.distance(g)<.006]; L=g.length/2
    if L<.25 or not LAND.intersects(g.representative_point().buffer(.01)): continue
    if len(n)==1 and n[0] in('asphalt','gutter'): continue            # a notch in one surface's own edge is not a strip
    c=g.representative_point(); bad.append((int(K.query([c.x,c.y])[1])*4,'+'.join(n),L,g))
tot={}
for s,k,L,g in bad: tot[(s//40*40,k)]=tot.get((s//40*40,k),0)+L
s=sum(b[2] for b in bad); W=[round(b[3].area/b[2]*39.4,1) for b in bad]; print('FAIL' if s>2 else 'ok  ',sys.argv[1].split('/')[-1],'%.1f m of grass slivers under 9 in between hard surfaces, %d pieces:'%(s,len(bad)),{k:round(v,1) for k,v in sorted(tot.items(),key=lambda x:-x[1])[:16]})
if bad: print('   widths in inches, longest first:',[(b[0],round(b[2]),w) for b,w in sorted(zip(bad,W),key=lambda q:-q[0][2])[:14]])
if len(sys.argv)>3 and bad:
    ALLT=np.concatenate([t for t,u in PL.values()]); E=np.concatenate([ALLT[:,[0,1]],ALLT[:,[1,2]],ALLT[:,[2,0]]]); ES=shapely.linestrings(E[:,:,[0,2]]); tr=shapely.STRtree(ES); made=0; ar=0.
    def high(x,z):
        i=tr.query_nearest(shapely.Point(x,z)); i=i[:6]; o=[]
        for q in i: a,b=E[q]; s=b-a; L=s[0]**2+s[2]**2; u=0 if L<1e-12 else min(1,max(0,((x-a[0])*s[0]+(z-a[2])*s[2])/L)); o.append(a[1]+u*s[1])
        return max(o)
    for s,k,L,g in bad:
        m='walk' if 'walk' in k else ('concrete' if 'concrete' in k else k.split('+')[0]); g=g.buffer(.004,join_style='mitre',mitre_limit=2.).simplify(.002); g=max(getattr(g,'geoms',[g]),key=lambda x:x.area)
        cand=[(np.hypot(tri(p).mean(1)[:,0]-g.centroid.x,tri(p).mean(1)[:,2]-g.centroid.y),p) for p in d['parts'] if p['m']==m and len(p['t'])]; best=min(cand,key=lambda q:q[0].min()); p=best[1]
        ok=np.argsort(best[0]); t0=None
        for q in ok[:40]:
            i=p['t'][3*q:3*q+3]; X=np.array([[p['v'][3*a],p['v'][3*a+2],1] for a in i])
            if abs(np.linalg.det(X))>.02: t0=np.linalg.solve(X,np.array([p['u'][2*a:2*a+2] for a in i])); break
        if t0 is None: continue
        base=len(p['v'])//3; w=bool(p.get('w')) and len(p['w'])==base; pts={}
        for t in shapely.constrained_delaunay_triangles(g).geoms:
            ids=[]
            for x,z in t.exterior.coords[:3]:
                q=(round(x,4),round(z,4))
                if q not in pts: pts[q]=base+len(pts); p['v']+=[q[0],round(float(high(x,z)),4),q[1]]; p['u']+=[round(float(a),4) for a in np.array([x,z,1])@t0]; p['w']+=[0.0] if w else []
                ids.append(pts[q])
            v=np.array([p['v'][3*a:3*a+3] for a in ids]); p['t']+=ids if soup.up(v[None])[0] else [ids[0],ids[2],ids[1]]
        made+=1; ar+=g.area
    safejson.save(d,sys.argv[3]); print('   %d slivers laid, %.2f m2'%(made,ar))
