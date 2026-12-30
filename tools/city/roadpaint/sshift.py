# sshift.py OLDWAYS NEWWAYS NEWPLAN PIECES.tsv : how far the open lanes of a changed piece moved sideways against the old file (m, + left of a->b), at places where both have the same number: S has to move by the opposite
import sys,csv,collections; OW,NW,TS=sys.argv[1:4]; sys.argv=['x']
from street import *; import isl
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); I=[int(r[0]) for r in list(csv.reader(open(TS,encoding='utf-8'),delimiter='\t'))[1:]]
def lanes(f):
    d=collections.defaultdict(list)
    for t,k,_,P in isl.ways(f):
        if t=='L' and k[0] in I: d[k[0]].append(np.array(P))
    return d
A,B=lanes(OW),lanes(NW)
def lat(i,Ps,s):
    Q=c.P[i]; p,q=at(Q,np.array([s-.5,s+.5])); t=(q-p)/np.hypot(*(q-p)); m=(p+q)/2; o=[]
    for P in Ps:
        r=P-m; al=r@t; k=np.abs(al).argmin()
        if abs(al[k])<1.: o.append(-(r[k,0]*t[1]-r[k,1]*t[0]))
    return sorted(o)
for i in I:
    L=cum(c.P[i])[-1]; d=[]; cn=collections.Counter()
    for s in np.arange(3,L-3,3.):
        a,b=lat(i,A[i],s),lat(i,B[i],s); cn[len(a),len(b)]+=1
        if len(a)==len(b) and a: d.append(np.mean(b)-np.mean(a))
    print(i,'L%.0f'%L,'old|new lanes at the places',dict(cn),'| moved' ,('%.2f (%.2f to %.2f) at %d places'%(np.median(d),min(d),max(d),len(d))) if d else 'no place with the same number')
