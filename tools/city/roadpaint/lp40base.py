# lp40base.py : lane plan of root40 before the sets of the fourth ten: root30's plan + MEDIANS' widths of the fourth ten (kit42)
import sys; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
K='C:/Users/mcgee/PSXWork/medians145/'; F='/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'; R='D:/Claude Code/scratch_1224/batch1/root30/Assets/PSXRacing/Resources/'
a=Lanes(R+'charlotte_laneplan_read.bytes'); q=Lanes(K+'kit42'+F); o=Lanes(K+'kit31'+F); c=City(R+'charlotte_city.bytes'); T4=sorted({int(w) for l in open('C:/Users/mcgee/PSXWork/batch1/from_medians/chains_ten4.txt') for w in l.split()[2:]})
def cmp(x,y,i):
    L=cum(c.P[i])[-1]; s=np.arange(0,L+.01,2.); X,Y=x.get(i,L),y.get(i,L); r=[]
    for col in (1,2,3):
        f=lambda k: np.interp(s,k[k[:,col]==k[:,col],0],k[k[:,col]==k[:,col],col]) if len(k) and (k[:,col]==k[:,col]).any() else np.full(len(s),np.nan)
        u,v=f(X),f(Y); r.append(round(float(np.nanmax(np.abs(u-v))),2) if (np.isfinite(u)&np.isfinite(v)).any() else (0. if np.isfinite(u).any()==np.isfinite(v).any() else 99.))
    return r
for i in T4:
    if a.r[i]!=q.r[i]:
        h=(a.r[i][:3].hex(),q.r[i][:3].hex(),len(a.r[i]),len(q.r[i])); d=cmp(a,q,i); print(i,(c.E[i].get('name') or '')[:22],'%.0f m'%cum(c.P[i])[-1],h,'left right S moved',d,'mine since kit31' if a.r[i]!=o.r[i] else '')
        if a.r[i]==o.r[i]: a.r[i]=q.r[i]
        else: print('   kept mine')
a.write('lp40_base.bytes')
