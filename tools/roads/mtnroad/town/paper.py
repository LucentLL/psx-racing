# paper.py <json> : on the file alone, before a build: turned faces, edges between neighbours, paint on its surface
import sys,json,numpy as np,soup
d=json.load(open(sys.argv[1])); wp=np.load('waypoints.npy'); lap=lambda P: 4*int(np.hypot(*(wp[:,[0,2]]-P).T).argmin()); H=[];
for p in d['parts']:
    t=np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); cr=(t[:,1,0]-t[:,0,0])*(t[:,2,2]-t[:,0,2])-(t[:,2,0]-t[:,0,0])*(t[:,1,2]-t[:,0,2]); f=cr>2e-2
    if f.any() and p['m'] not in('curbface',): print('turned',p['m'],[(lap(x[:,[0,2]].mean(0)),round(float(a)/2,3)) for x,a in zip(t[f],cr[f])][:8])
    if p['m'] in('asphalt','gutter','walk','concrete','gravel','sand'): H.append(t)
S=soup.Top(np.concatenate(H))
for p in d['parts']:
    if p['m'] not in('white','yellow'): continue
    t=np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); c=t.mean(1); y,_=S.at(c[:,[0,2]]); q=(c[:,1]-y)*1000; b=(q<2)|(q>25)
    if b.any(): print('paint',p['m'],p['k'],[(lap(x[[0,2]]),round(float(a))) for x,a in zip(c[b],q[b])][:14],b.sum(),'of',len(b))
