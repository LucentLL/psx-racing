import sys,struct,numpy as np
from shapely.geometry import Polygon,Point
from shapely.ops import unary_union
b=open(sys.argv[1],'rb').read(); p=8; L=[[],[]]
for ps in range(2):
    n,=struct.unpack_from('<i',b,p); p+=4
    for i in range(n):
        k,c=b[p],b[p+1]; p+=2; q=np.frombuffer(b,'<f4',2*k,p).reshape(-1,2).astype(float); p+=8*k+24; L[ps].append((c,Polygon(q).buffer(0)))
Z=[z for c,z in L[0]]; Y=[(c,q) for c,q in L[1]]
import os; A=sys.argv[2:]; tr=A[0]; os.environ['PAINT_ZONES']=tr; sys.argv=['x']; sys.path.insert(0,'.'); import paintplan as pp,glob
IT=[(os.path.basename(f)[:2],it) for f in sorted(glob.glob(tr+'/??.txt')) for it in pp.load(f) if it['kind'] in('Y2','W1','Y1')]
for w in A[1:]:
    x=np.array(list(map(float,w.split(',')))); best=min(((np.hypot(*(P-x).T).min(),f,it,P) for f,it in IT for P in [pp.smooth(it['xy'],.4 if 'lam' in it else 1.,it.get('lam'))]),key=lambda t:t[0]); d,f,it,P=best
    i=int(np.hypot(*(P-x).T).argmin()); j=min(max(i,3),len(P)-4); t=P[j+3]-P[j-3]; t/=np.hypot(*t); n=np.array([-t[1],t[0]]); r=''
    for s in np.arange(-4,4.01,.25):
        q=x+t*s+n*0; pt=Point(*q); inz=any(z.contains(pt) for z in Z); pa=any(c==(it['kind'][0]=='Y') and pl.distance(pt)<.2 for c,pl in Y); r+={(0,0):'.',(1,0):'o',(0,1):'p',(1,1):'#'}[(int(inz),int(pa))]
    print(w,f,it['frame'],it['ln'],'%.2f'%d,r)
