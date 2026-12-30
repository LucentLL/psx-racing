# coverwhat.py <wide.json> <dump> <station>... : along a side road's middle and both edges, every metre: its own height, the laid land, the stage's own ground over or under it (inches), the field's sd there, the nearest lap metre
import sys,json,numpy as np,soup
from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); wp=np.load('wp/gap.npy') if 'gap' in sys.argv[1] else np.load('waypoints.npy') if 'join' in sys.argv[1] or 'brock' in sys.argv[1] else np.load(sys.argv[2+0] if 0 else 'wp/%s.npy'%sys.argv[1].split('/')[-1][:4].rstrip('0123456789'))
up=lambda k: G[k][soup.up(G[k])]
gr=soup.Top(np.concatenate([up(k) for k in G if k[0].startswith('GroundN')])); ro=soup.Top(np.concatenate([up(k) for k in G if k[0].startswith('SideRoad_') and 'Edge' not in k[0]])); la=soup.Top(np.concatenate([up(k) for k in G if k[0].startswith('WideRoad') or k[0].startswith('Wide_')] or [np.zeros((1,3,3))]))
F={(a,b):i for i,(a,b) in enumerate(zip(d['gx'],d['gz']))}; T=cKDTree(wp[:,[0,2]])
print('names',sorted({k[0].split('_')[0] for k in G}))
for s in map(float,sys.argv[3:]):
    r=min(d['roads'],key=lambda r:abs(r['st']-s)); p=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; print('==',r['name'] or r['cls'],round(r['st']),'w',r['w'],'side',r['side'],'len',round(c[-1]))
    for m in np.arange(0,min(c[-1],46),2.):
        q=np.array([np.interp(m,c,p[:,k]) for k in(0,1)]); u=np.array([np.interp(m+.5,c,p[:,k])-np.interp(m-.5,c,p[:,k]) for k in(0,1)]); u/=np.hypot(*u)+1e-9; n=np.array([u[1],-u[0]]); X=np.array([q+n*o*r['w']/2 for o in(-.9,0,.9)]); y=ro.at(X)[0]; g=gr.at(X)[0]; l=la.at(X)[0]
        f=F.get((int(round(q[0]/2)),int(round(q[1]/2)))); own=float(np.interp(m,c,r['y'])); j=int(T.query(q)[1])
        print('%4.0f m at %7.1f %7.1f y %6.2f | road %s | ground over it %s | laid %s | field sd %s gy %s | lap %d m, %.0f off'%(m,*q,own,' '.join('%6.2f'%v if v>-1e8 else '   -  ' for v in y),' '.join('%5.0f'%((a-b)*39.4) if a>-1e8 and b>-1e8 else '  -  ' for a,b in zip(g,y)),' '.join('%5.0f'%((a-b)*39.4) if a>-1e8 and b>-1e8 else '  -  ' for a,b in zip(l,y)),'%.1f'%d['sd'][f] if f is not None else '-','%.2f'%d['gy'][f] if f is not None else '-',j*4,np.hypot(*(q-wp[j,[0,2]]))))
