# drawnvsbuilt.py <file> <dump> <station> ... : a side road's height as my land tools think the game draws it (banks.drawn) against what was built, along five rows: the difference in inches must be nothing
import sys,json; MY=sys.argv[:]; AR=MY; import soup; src=open('banks.py',encoding='utf-8').read(); sys.argv=['x',AR[1],AR[1]]; exec(src[:src.index("fill=lambda")])
AR=MY; G=soup.read(AR[2]); ro=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith('SideRoad_') and not k[0].startswith('SideRoad_W') and 'Edge' not in k[0]])); la=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith('SideRoad_W') and 'SidePaint' not in k[1]]))
for a in map(float,AR[3:]):
    R=min(RO,key=lambda R:abs(R[0]['st']-a)); r,L,c,y,_,b=R; O,e=leaves(R); print('==',r['name'] or r['cls'],round(r['st']),'w',r['w'],'w0',r.get('w0'),'rows leave at',e.round(1).tolist())
    for q in np.arange(1.,min(c[-1],24),1.5):
        p=np.array(L.interpolate(q).coords[0]); g=np.array(L.interpolate(min(q+.5,c[-1])).coords[0])-np.array(L.interpolate(max(q-.5,0)).coords[0]); g/=np.hypot(*g); la_=np.linspace(-.42,.42,5)*r['w']; X=p+np.c_[g[1],-g[0]]*la_[:,None]; h=drawn(R,X,np.full(5,q),np.interp(np.full(5,q),c,y)); B=ro.at(X)[0]; l=la.at(X)[0]
        print('%5.1f m  built - formula: %s | laid land - built: %s'%(q,' '.join('%+5.1f'%((x-z)*39.4) if x>-1e8 else '   - ' for x,z in zip(B,h)),' '.join('%+5.1f'%((x-z)*39.4) if x>-1e8 and z>-1e8 else '   - ' for x,z in zip(l,B))))
