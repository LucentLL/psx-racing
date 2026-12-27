# every traffic lane of the wide stretch: how far its middle keeps from the pavement's edge and from masts, on 1 m steps along the lap
import sys; sys.path.insert(0,'.')
from hw import *; from ends import S0,S1,game
from shapely.geometry import Polygon,Point
J=json.load(open(sys.argv[1] if len(sys.argv)>1 else 'mesh/brock_wide.json')); i0=J['i0']; R=[Polygon(np.array(r['p']).reshape(-1,2)).buffer(0) for r in J['pave']]; pv=R[0]
for r in R[1:]: pv=pv.symmetric_difference(r)
gs=np.arange(S0,S1,1.); lane=lambda a,g: np.interp(g/4-i0,range(len(J[a])),J[a]); out={'oncoming':[], 'with':[]}
M_=[np.array([m['foot'][0],m['foot'][-1]]) for m in J['masts']]
for s in gs:
    g=game(s)
    if J['noBack'][0]-0<=g: 
        lanes=[('with',1.6+lane('lf',g))]
    else: lanes=[('oncoming',-1.6+lane('lb',g)),('with',1.6+lane('lf',g))]
    for n,v in lanes:
        p=S.at(s)+S.right(s)*v; q=Point(p); d=pv.boundary.distance(q)*(1 if pv.contains(q) else -1); mm=min(np.hypot(*(p-m)) for m in M_); out[n].append((g,v,d,mm))
for n,a in out.items():
    a=np.array(a); print(n,'least to the pavement edge %.2f m, least to a mast %.2f m'%(a[:,2].min(),a[:,3].min()))
    bad=a[a[:,2]<1.25]; prev=-99
    for g,v,d,mm in bad:
        if g-prev>2.5: print('   edge nearer than 1.25 m from %.0f m, lane %.2f, edge %.2f'%(g,v,d),end='')
        prev=g
    print()
    for g,v,d,mm in a[a[:,3]<2.6]: print('   mast %.2f m from the lane middle at %.0f m, lane %.2f'%(mm,g,v))
