# uc/offcity.py DATA TILELIST : over the whole city, does a street that touches none of the lap's tiles lie as in today's game? line, ends, lanes, heights, lane records, medians, crosswalks, mouths. Cut streets are joined again first. 0 finds expected.
import sys,struct,json,os,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F,todaycity
from shapely.geometry import LineString
D=sys.argv[1]; k=F.Kit(D); t=todaycity.city(); LAB='C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_'; tl={tuple(map(int,l.split(','))) for l in open(sys.argv[2]) if l.strip()}; T0=len(t.E)
def tiles(P):
    o=set()
    for a,b in zip(P,P[1:]):
        m=max(1,int(np.hypot(*(b-a))//4)); o|={(int(x//256),int(z//256)) for x,z in (a+(b-a)*i/m for i in range(m+1))}
    return o
frm={}
for e in range(T0,len(k.E)): frm.setdefault(k.E[e][0],[]).append(e)
F_=[]; near=[]; off=set()
for e in range(T0):
    if tiles(t.P[e])&tl or tiles(k.P[e])&tl: continue
    off.add(e); P=k.P[e]; w=[e]
    while k.E[w[-1]][1]!=t.E[e][1] and frm.get(k.E[w[-1]][1]) and len(w)<9: w.append(frm[k.E[w[-1]][1]][0]); P=np.vstack([P,k.P[w[-1]][1:]])
    if [k.E[e][0],k.E[w[-1]][1]]!=t.E[e][:2]: F_.append(('ends',e)); continue
    d=LineString(P).hausdorff_distance(LineString(t.P[e])) if len(w)>1 or P.shape!=t.P[e].shape or np.abs(P-t.P[e]).max()>.005 else 0
    if d>.05: F_.append(('line %.1f ft'%(d*3.28),e))
    for q in w:
        if k.E[q][3:12]!=t.E[e][3:12]: F_.append(('lanes or flags',e))
    a,b=t.H.get(e),k.H.get(e)
    if len(w)==1 and ((a is None)!=(b is None) or a is not None and (len(a[0])!=len(b[0]) or np.abs(a[0]-b[0]).max()>0)): F_.append(('heights',e))
    if len(w)>1: near.append((e,w[1:]))
r=F.R+'charlotte_'
for q in('laneplan','laneplan_read'):
    x=[bytes(v) for v in F.PE.lane_records(k.rd(r+q+'.bytes'))[0]]; y=[bytes(v) for v in F.PE.lane_records(open(LAB+q+'.bytes','rb').read())[0]]; c={e for e,_ in near}
    F_+=[(q,e) for e in off if e not in c and x[e]!=y[e]]
print(len(off),'streets off the lap\'s tiles;',len(near),'of them cut in two on their own line:',near); print(len(F_),'finds'); [print(*f) for f in F_[:40]]
for e in range(T0,len(k.E)):
    if e not in {q for _,w in near for q in w} and not tiles(k.P[e])&tl: print('NEW STREET OFF THE LAP',e,k.names[k.E[e][2]])
for f in('CityTracks','CityCheckpoints'):
    q=os.path.join(D,F.R,f); print(f,'differ from today:',[n for n in sorted(os.listdir(q)) if n.endswith('.json') and open(q+'/'+n,'rb').read()!=open('C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/'+f+'/'+n,'rb').read()])
