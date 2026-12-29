# legw.py : outer curbs of the ten along every frame (MEDIANS' rows on the chains of the map lines): v left / v right every 10 m
import os,sys,re; os.environ['PAINT_ZONES']='C:/Users/mcgee/PSXWork/lanes145/paint/b1'; sys.argv=['x']
import paintzones as P; from street import *; from shapely.geometry import LineString
c=City('C:/Users/mcgee/PSXWork/lanes145/gate/root9/Assets/PSXRacing/Resources/charlotte_city.bytes'); M='C:/Users/mcgee/PSXWork/batch1/from_medians/'
CH={}
for l in open(M+'chains_ten.txt'):
    w=l.split(); ids=[int(x) for x in w[2:]]; pts=None
    for k,i in enumerate(ids):
        q=np.array(c.P[i])
        if pts is None:
            nx=np.array(c.P[ids[1]]) if len(ids)>1 else None; e=c.E[i]
            if nx is not None: q=q if min(np.hypot(*(q[-1]-nx[0])),np.hypot(*(q[-1]-nx[-1])))<.6 else q[::-1]
            else:
                a=w[0][:2]; o=P.frame(a)[0] if a not in('TR','BC') else q[0]; q=q if np.hypot(*(q[0]-o))<np.hypot(*(q[-1]-o)) else q[::-1]
            pts=q
        else: q=q if np.hypot(*(q[0]-pts[-1]))<np.hypot(*(q[-1]-pts[-1])) else q[::-1]; pts=np.vstack([pts,q[1:]])
    CH[w[0]]=pts
G=[]
for l in open(M+'curbs_ten.txt'):
    w=l.split('#')[0].split()
    if len(w)<3: continue
    Q=CH[w[0]]; kv=[tuple(map(float,x.split(','))) for x in w[2:]]; s=np.arange(kv[0][0],kv[-1][0],1.); v=np.interp(s,[a for a,_ in kv],[b for _,b in kv]); T=at(Q,s); D=at(Q,np.minimum(s+.5,cum(Q)[-1]))-at(Q,np.maximum(s-.5,0)); D/=np.hypot(*D.T)[:,None]; N=np.c_[-D[:,1],D[:,0]]; G.append(LineString(T+N*(v if w[1]=='L' else -v)[:,None]))
for pl in ('MK','T3','T4','TT','T5','T6','T8','T9','BL','CA'):
    for fr in (pl,pl+'w',pl+'e'):
        O,d,n=P.frame(fr); o=[]
        for u in (range(-100,105,10) if fr==pl else range(12,95,10)):
            p=O+d*u; ray=LineString([p-n*14,p+n*14]); h=[]
            for g in G:
                x=ray.intersection(g)
                for q in ([x] if x.geom_type=='Point' else getattr(x,'geoms',[])): h.append(float((np.array([q.x,q.y])-p)@n))
            a=[v for v in h if v>1.2]; b=[v for v in h if v<-1.2]
            if a or b: o.append('%d:%s/%s'%(u,'%.1f'%min(a) if a else '-','%.1f'%max(b) if b else '-'))
        print(fr,' '.join(o))
