# uc/streetmissing.py DATA CHECKED.tsv OUT.tsv [LAID.txt] : "street missing" marks for LANES' arrows. One row per missing mouth and direction of travel on the main road; on a divided road the far roadway has its own row (left turn).
# LAID.txt = numbers of the places whose street has been laid since (state = laid: as if the row were not there)
import sys,csv,os,collections,numpy as np,shapely; sys.path.insert(0,'uc'); import streetfile as F; from shapely.geometry import LineString,Point
D,INP,OUT=sys.argv[1:4]; laid=set(open(sys.argv[4]).read().split()) if len(sys.argv)>4 else set(); k=F.Kit(D); LN=[LineString(p) for p in k.P]; T=shapely.STRtree(LN); O=[]; far=0; C=collections.Counter()
def loc(i,p):
    l=LN[i]; s=l.project(p); a,b=(np.array(l.interpolate(v).coords[0]) for v in(max(s-4,0),min(s+4,l.length))); u=(b-a)/(np.hypot(*(b-a))+1e-9); c=np.array(p.coords[0])-a; return s,'left' if u[0]*c[1]-u[1]*c[0]>0 else 'right',u,l.distance(p)
for r in csv.DictReader(open(INP,encoding='utf-8'),delimiter='\t'):
    if int(r['class'])<2 or r['verdict']=='out': continue
    p=Point(float(r['x']),float(r['z'])); i=int(r['piece']); s,sd,u,d=loc(i,p); one=bool(k.E[i][4]&2); add=lambda e,s,sd,tr:O.append((e,'b' if tr=='fwd' else 'a','%.1f'%s,sd,sd if tr=='fwd' else {'left':'right','right':'left'}[sd],tr,r['order'],'laid' if r['order'] in laid else 'missing',r['x'],r['z'],r['name'],k.names[k.E[i][2]],r['class'],r['verdict'])); add(i,s,sd,'fwd')
    if not one: add(i,s,sd,'back'); C['two-way']+=1; continue
    C['one-way']+=1; best=None
    for j in T.query(p.buffer(55)):
        j=int(j)
        if j==i or not k.E[j][4]&2 or k.E[j][3]!=k.E[i][3] or k.E[j][2]!=k.E[i][2]: continue
        q=loc(j,p)
        if q[2]@u<-.8 and q[1]=='left' and q[3]>d and 0.5<q[0]<LN[j].length-.5 or (q[2]@u<-.8 and q[1]=='left' and q[3]>d and q[3]<48): best=(q[3],j,q[0]) if best is None or q[3]<best[0] else best
    if best: add(best[1],best[2],'left','fwd'); far+=1
open(OUT,'w',encoding='utf-8').write('piece\tend\ts_m\tside\tturn\ttravel\torder\tstate\tx\tz\tname\tmain_road\tclass\tverdict\n'+''.join('\t'.join(map(str,o))+'\n' for o in O)); print(len(O),'rows,',dict(C),', far roadway found',far); a=[o for o in O if 'albemarle road' in o[11].lower()]; print('Albemarle Road',len(a),'rows',len({o[6] for o in a}),'places',collections.Counter(o[4] for o in a)); print(*a[:6],sep='\n')
