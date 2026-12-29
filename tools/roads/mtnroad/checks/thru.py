# thru.py <file.json> <dump> <wp.npy> <lap m> : what of the stage stands over the laid pavement near a place, which surface, how high
import sys,json,numpy as np,soup
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); wp=np.load(sys.argv[3]); 
for m in map(float,sys.argv[4:]):
    c=wp[int(m/4),[0,2]]; t=wp[min(int(m/4)+1,len(wp)-1),[0,2]]-wp[max(int(m/4)-1,0),[0,2]]; t/=np.hypot(*t); n=np.array([t[1],-t[0]]); F=[]
    for p in d['parts']:
        if p['m'] in('asphalt','gutter','gravel'): v=np.array(p['v'],float).reshape(-1,3); q=v[np.array(p['t']).reshape(-1,3)]; k=np.hypot(*(q.mean(1)[:,[0,2]]-c).T)<16; F.append(q[k])
    ST=soup.Top(np.concatenate(F)); a,b=np.meshgrid(np.arange(-8,8.01,.1),np.arange(-8,8.01,.1),indexing='ij'); X=c+a.ravel()[:,None]*t+b.ravel()[:,None]*n; y=ST.at(X)[0]; print('== %d m'%m)
    for k in G:
        if k[0].startswith(('SideRoad_W','Paint','Line')): continue
        T=G[k]; T=T[np.hypot(*(T.mean(1)[:,[0,2]]-c).T)<25]; T=T[soup.up(T)] if len(T) else T
        if not len(T): continue
        h=soup.Top(T).at(X)[0]; w=(h>-1e8)&(y>-1e8)&(h>y+.004)&(h<y+4)
        if w.any(): i=np.nonzero(w)[0]; print('  %s|%s: %.2f m2, up to %.1f in, along %.1f to %.1f, off %.1f to %.1f'%(k[0],k[1][:18],w.sum()*.01,(h-y)[w].max()*39.4,a.ravel()[i].min(),a.ravel()[i].max(),b.ravel()[i].min(),b.ravel()[i].max()))
