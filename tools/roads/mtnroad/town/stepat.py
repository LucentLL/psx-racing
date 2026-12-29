# stepat.py <wide.json> <dump> <st> ... : at a mouth, each walked line's place and height of its greatest step
import sys,json,numpy as np,soup,shapely
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); up=lambda L: soup.Top(np.concatenate(L))
hard=up([t[soup.up(t)] for (n,m),t in G.items() if n.startswith('SideRoad_W') and any(k in m for k in('SideAsphalt','Gutter','SideGravel','WideWalk','WideCurb'))]); laid=[(n,m,t[soup.up(t)]) for (n,m),t in G.items() if n.startswith('SideRoad_W')]; L=up([t for _,_,t in laid]); own=np.concatenate([[(n,m)]*len(t) for n,m,t in laid]); R=up([t[soup.up(t)] for (n,m),t in G.items() if n.startswith('SideRoad_') and not n.startswith('SideRoad_W')])
PV=shapely.union_all([shapely.make_valid(shapely.Polygon(t)) for p in d['parts'] if p['m'] in ('asphalt','gravel','sand','gutter') for t in np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)[:,:,[0,2]]]).buffer(.02); shapely.prepare(PV)
for st in map(float,sys.argv[3:]):
    r=min((r for r in d['roads'] if r.get('cont')==3),key=lambda r:abs(r['st']-st)); q=np.array(r['xz']).reshape(-1,2); a=(q[1]-q[0])/np.hypot(*(q[1]-q[0])); n=np.array([a[1],-a[0]]); hw=max(r['w']*.42,r['w0']*.3); v=np.linspace(-hw,hw,9); B=q[0]+n*v[:,None]; xs=np.arange(-1.,8.,.05); I=np.stack([shapely.contains_xy(PV,*(B+a*x).T) for x in xs]); print(r['name'] or r['cls'],r['st'],'y0 %.2f'%0)
    for i in range(9):
        xc=xs[np.nonzero(I[:,i])[0].max()] if I[:,i].any() else 0.; x=xc+np.arange(-1.2,1.201,.05); P=B[i]+a*x[:,None]; l,j=L.at(P); s,_=R.at(P); h=np.maximum(l,s); k=np.abs(np.diff(h)).argmax(); f=lambda q: ('laid '+own[j[q]][1][-14:]) if l[q]>=s[q] else 'way'
        print('  v %+.1f edge %.2f: step %+.1f in at %.2f from %s to %s; laid %.3f way %.3f | laid %.3f way %.3f'%(v[i],xc,(h[k+1]-h[k])*39.4,x[k],f(k),f(k+1),l[k],s[k],l[k+1],s[k+1]))
