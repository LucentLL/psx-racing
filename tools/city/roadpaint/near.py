# near.py ZONE U0 U1 [V0 V1] : what the other places' traces carry inside that stretch, in this zone's own meters
import sys,os; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
import paintzones as Z,paintplan as P,json,numpy as np,re
PZ=os.environ['PAINT_ZONES']; zz=json.load(open(PZ+'/zones.json')); O,d,n=Z.frame(A[0]); u0,u1=map(float,A[1:3]); v0,v1=(map(float,A[3:5]) if len(A)>4 else (-13,13))
for f in sorted({z['file'] for z in zz.values()}):
    if f==zz[A[0]]['file'] or not os.path.exists(PZ+'/%s.txt'%f): continue
    fr=f
    for l in open(PZ+'/%s.txt'%f,encoding='utf-8'):
        l=l.split('#')[0].strip()
        if l.startswith('frame'): fr=l.split()[1]; continue
        p=[tuple(map(float,q.split(','))) for q in l.split() if re.fullmatch(r'-?[\d.]+,-?[\d.]+',q)]
        if not p: continue
        o,e,m=Z.frame(fr); q=np.array([o+e*a+m*b for a,b in p])-O; q=np.c_[q@d,q@n]
        if q[:,0].max()>=u0 and q[:,0].min()<=u1 and any(v0<=y<=v1 and u0-30<=x<=u1+30 for x,y in q): print(f,fr,l.split()[0],' '.join('%.1f,%.2f'%tuple(x) for x in q),' '.join(w for w in l.split()[1:] if '=' in w or w in('hidden','hold')))
