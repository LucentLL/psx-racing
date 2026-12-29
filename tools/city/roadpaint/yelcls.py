# yelcls.py LIST : where each yellow step lies: the zones round it (u,v), how far the rim is, and the nearest traced yellow line's end
import sys,re,numpy as np,os,json; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
import paintzones as Z; T=os.environ['PAINT_ZONES']; Y=[]
for f in sorted({z['file'] for z in Z.ZONES.values()}):
    p=T+'/%s.txt'%f
    if not os.path.exists(p): continue
    fr=None
    for l in open(p,encoding='utf-8'):
        t=l.split('#')[0].split()
        if not t: continue
        if t[0]=='frame': fr=t[1]
        elif t[0] in('Y2','Y1','YB'):
            O,d,n=Z.frame(fr); P=np.array([[float(x) for x in w.split(',')] for w in t[1:] if re.match(r'-?[\d.]+,-?[\d.]+$',w)]); Y.append((fr,t[0],O+P[:,:1]*d+P[:,1:]*n,P))
for l in open(A[0]):
    m=re.search(r'(\w\w) +yellow steps (\d+) in.*\((-?[\d.]+),(-?[\d.]+)\)',l)
    if not m: continue
    p=np.array([float(m[3]),float(m[4])]); o=[]
    for k,z in Z.ZONES.items():
        O,d,n=Z.frame(k); u=(p-O)@d; v=(p-O)@n
        for r in z['road']:
            a,b=r[0][0],r[-1][0]
            if a-25<u<b+25 and abs(v)<14: o.append('%s u%.1f v%.2f [%g..%g]'%(k,u,v,a,b))
    q=[]
    for fr,k,C,P in Y:
        for i in(0,-1):
            e=np.hypot(*(C[i]-p))
            if e<4: q.append('%s %s end %s %.1f m'%(fr,k,P[i],e))
    print(m[1],m[2]+' in',m[3],m[4],'|',' ; '.join(o),'|',' ; '.join(q))
