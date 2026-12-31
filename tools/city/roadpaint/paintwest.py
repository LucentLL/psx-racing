# the west piece meets the two-way part: over its last 35 m each line runs over to the one it goes on in
import json,numpy as np
W=json.load(open('tmp/west.json')); S=json.load(open('tmp/_n.json'))
P=[(o,np.array(o['pts'])) for o in S if '1911' in o['road'] and len(o['pts'])>9]; c=np.array([5436.4,2006.5])
for o in W:
    q=np.array(o['pts']); 
    if o['kind'] not in('lane line','yellow') or np.hypot(*(q-c).T).min()>16 or len(q)<9: continue
    end=np.hypot(*(q[0]-c))<np.hypot(*(q[-1]-c)); p=q[::-1] if end else q; e=p[-1]; b=[]
    for x,r in P:
        if x['kind']!=o['kind'] or x['col']!=o['col']: continue
        r=r if np.hypot(*(r[0]-c))<np.hypot(*(r[-1]-c)) else r[::-1]; t=r[5]-r[0]; t/=np.hypot(*t); n=np.array([-t[1],t[0]]); k=int(np.hypot(*(r-e).T).argmin()); z=r[k] if (e-r[0])@t>0 else r[0]; b.append((float((z-e)@n),n))
    d,n=min(b,key=lambda v:abs(v[0])); print(o['road'],o['kind'],'sideways to the line it goes on in, m',round(d,2))
    u=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; f=np.clip((u-u[-1]+35)/35,0,1); p=p+n*(d*f*f*(3-2*f))[:,None]; o['pts']=np.round(p[::-1] if end else p,2).tolist()
json.dump(S+W,open('tmp/_w.json','w')); print(len(S)+len(W))
