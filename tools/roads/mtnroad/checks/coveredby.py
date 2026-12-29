# coveredby.py <wide.json> <dump> [station...] : every surface of the stage that lies over a side road (2 in to 16 ft over its own asphalt), by the surface's name: which builder forgot the side road. Without stations: all side roads of the file, only the faults
import sys,json,re,numpy as np,soup; from collections import defaultdict
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); up=lambda k: G[k][soup.up(G[k])]; B=defaultdict(list)
for k in G:
    n=re.sub(r'[\d_\-]+$','',k[0]) or k[0]; n='Laid' if k[0].startswith('Wide') else n
    if not re.match('Forest|Tree|Leaf|Bush|Grass|Rail|Guard|Sign|Fence|Pole|Start|Finish|Body|Spin|Lamp|Blob|Cloud|Sky',k[0]): B[n].append(up(k))
R=soup.Top(np.concatenate([up(k) for k in G if k[0].startswith('SideRoad') and 'Edge' not in k[0]])); T={n:soup.Top(np.concatenate(v)) for n,v in B.items() if not n.startswith('SideRoad') and sum(map(len,v))}
W=[float(x) for x in sys.argv[3:]]; L=[min(d['roads'],key=lambda r:abs(r['st']-s)) for s in W] if W else d['roads']; bad=0; seen=0; unseen=[]
for r in L:
    p=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; M=np.arange(1.,min(c[-1],60.),.5); q=np.array([[np.interp(m,c,p[:,k]) for k in(0,1)] for m in M]); u=np.array([[np.interp(m+.5,c,p[:,k])-np.interp(m-.5,c,p[:,k]) for k in(0,1)] for m in M]); u/=np.hypot(*u.T)[:,None]+1e-9; n=np.stack([u[:,1],-u[:,0]],1)
    O=np.linspace(-.85,.85,7)*r['w']/2; X=(q[:,None]+n[:,None]*O[None,:,None]).reshape(-1,2); y=R.at(X)[0]; out=[]
    if (y>-1e8).mean()<.3: unseen.append(round(r['st'])); continue      # its asphalt is not in this dump: nothing is known about it
    seen+=1
    for nm,t in T.items():
        g=t.at(X)[0]; m=(y>-1e8)&(g>y+.05)&(g<y+5)
        if m.sum()>=3: i=np.nonzero(m)[0]; h=(g-y)[i]*39.4; out.append('%s %.0f %% of it, %.0f to %.0f m out, up to %.0f in'%(nm,100*m.sum()/max((y>-1e8).sum(),1),M[i//7].min(),M[i//7].max(),h.max()))
    if out or W: bad+=bool(out); print('%-24s at %5.0f m %s: %s'%(r['name'] or r['cls'],r['st'],'R' if r['side']>0 else 'L','; '.join(out) or 'free'))
print('FAIL' if bad or not seen else 'ok  ','side roads under another surface: %d of the %d that are in the dump; NOT in it: %d %s'%(bad,seen,len(unseen),unseen))
