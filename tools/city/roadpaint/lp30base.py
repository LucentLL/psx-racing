# lp30base.py : lane plan of root30 before the sets of the third ten: MEDIANS' plan of the twenty (kit22) + his widths of the third ten (kit31)
import sys; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
K='C:/Users/mcgee/PSXWork/medians145/'; F='/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'; R='D:/Claude Code/scratch_1224/batch1/root20/Assets/PSXRacing/Resources/'
a=Lanes(R+'charlotte_laneplan_read.bytes'); t=Lanes(K+'kit22'+F); q=Lanes(K+'kit31'+F); c=City(R+'charlotte_city.bytes'); N=range(len(a.r)); D2={i for i in N if a.r[i]!=t.r[i]}; D3={i for i in N if a.r[i]!=q.r[i]}
def far(i,j):
    L=cum(c.P[i])[-1]; s=np.arange(0,L+.01,2.); x,y=t.get(i,L),q.get(i,L); o=[]
    for col in (1,2):
        f=lambda k: np.interp(s,k[k[:,col]==k[:,col],0],k[k[:,col]==k[:,col],col],left=np.nan,right=np.nan) if (k[:,col]==k[:,col]).any() else np.full(len(s),np.nan)
        u,v=f(x),f(y); o.append(float(np.nanmax(np.abs(u-v))) if (np.isfinite(u)&np.isfinite(v)).any() else (0. if np.isfinite(u).any()==np.isfinite(v).any() else 99.))
    return o
for i in sorted(D2&D3):
    o=far(i,0)
    if max(o)>.05: print('both',i,c.E[i]['name'],'left/right differ',np.round(o,2))
new=sorted(D3-D2); print('only the third ten',new)
T3=[int(w) for l in open('C:/Users/mcgee/PSXWork/batch1/from_medians/chains_ten3.txt') for w in l.split()[2:]]; print('in his chains',sorted(set(T3)&D2)); print('not in his chains',sorted(set(new)-set(T3)))
for i in new:
    if i in T3: t.r[i]=q.r[i]
t.write('lp30_base.bytes')
