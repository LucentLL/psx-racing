# sinkland.py <wide.json> <dump> <out.json> : the laid land stays 1.5 in under a side road that leaves over it, and under the feet of a rail; only heights of land points move
import sys,json,numpy as np,soup; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); S=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith('SideRoad_') and not k[0].startswith('SideRoad_W') and 'Edge' not in k[0]]))
R=[np.array(r['xz']).reshape(-1,2) for r in d['roads'] if r.get('cont')==3]; line=cKDTree(np.concatenate([q[0]+(q[-1]-q[0])*0+np.stack([np.interp(np.arange(0,45,.5),np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]),q[:,k]) for k in (0,1)],1)-q[0] for q in R]))
po=[k for k in G if k[1]=='RailPost' and k[0]=='WideFences']; q=np.concatenate([G[k] for k in po]).reshape(-1,36,3); T=cKDTree(q.mean(1)[:,[0,2]]); top=q[:,:,1].max(1); n=[0,0]
for p in d['parts']:
    if p['m'] not in ('verge','lawn','floor','grass','bed'): continue
    v=np.array(p['v'],float).reshape(-1,3); xz=v[:,[0,2]]; near=line.query(xz)[0]<6; y=np.where(near,S.at(xz)[0],-1e9); m=(y>-1e8)&(v[:,1]>y-.03); n[0]+=int(m.sum()); v[m,1]=y[m]-.04
    e,i=T.query(xz); m=(e<1.3)&(v[:,1]>top[i]-.62); n[1]+=int(m.sum()); v[m,1]=top[i][m]-.70; p['v']=[round(float(x),3) for x in v.reshape(-1)]
json.dump(d,open(sys.argv[3],'w'),separators=(',',':')); print('land points lowered: under side roads',n[0],', at rails',n[1])
