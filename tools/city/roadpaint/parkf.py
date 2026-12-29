# parkf.py CITY IN(frame lines) OUT : ROWF / CARF lines of a place's frame -> ROW / CAR lines on the street pieces (form of parking20.txt)
import sys; CT,SRC,OUT=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import paintzones as Z
c=City(CT); BB=[(p.min(0)-15,p.max(0)+15) for p in c.P]
def on(X):   # nearest piece: number, s, sideways (left +), distance past an end
    b=None
    for i,(lo,hi) in enumerate(BB):
        if (X<lo).any() or (X>hi).any() or not (c.E[i].get('name') or ''): continue
        P=c.P[i]; v=np.diff(P,axis=0); L=np.hypot(*v.T); t=np.clip(((X-P[:-1])*v).sum(1)/L**2,0,1); q=P[:-1]+v*t[:,None]; d=np.hypot(*(X-q).T); k=int(d.argmin())
        if d[k]<14 and (b is None or d[k]<b[0]-.01): n=np.array([-v[k][1],v[k][0]])/L[k]; b=(d[k],i,float(cum(P)[k]+t[k]*L[k]),float((X-q[k])@n))
    return b
o=['# made by parkf.py from %s'%SRC.split('/')[-1]]
for l in open(SRC):
    w=l.split('#')[0].split()
    if not w: continue
    O,d,n=Z.frame(w[1]); X=lambda u,v:O+d*u+n*v
    if w[0]=='ROWF':
        k=np.array(list(map(float,w[2:]))).reshape(-1,3); us=np.unique(np.r_[np.arange(k[0,0],k[-1,0],2.),k[-1,0]]); R=[]
        for u in us:
            a,b=np.interp(u,k[:,0],k[:,1]),np.interp(u,k[:,0],k[:,2]); m=on(X(u,(a+b)/2))
            if m is None: print('no piece',l.strip()[:60],u); continue
            _,i,s,v=m; P=c.P[i]; p=at(P,[s])[0]; t=tan(P,s); nn=np.array([-t[1],t[0]]); R.append((i,s,float((X(u,a)-p)@nn),float((X(u,b)-p)@nn),0<s<cum(P)[-1]))
        for i in dict.fromkeys(r[0] for r in R):
            q=sorted({(round(s,1),round(a,2),round(b,2)) for j,s,a,b,ok in R if j==i and ok})
            if len(q)<3: print('short rest left out',i,c.E[i]['name'],q); continue
            e=[q[0]]
            for z in q[1:-1]:
                if z[0]-e[-1][0]>=10 and q[-1][0]-z[0]>=5: e.append(z)
            e.append(q[-1]); o.append('ROW %d  %s   # %s'%(i,'  '.join('%.1f %.2f %.2f'%z for z in e),w[1])); print(o[-1][:110],c.E[i]['name'])
    else:
        G={}
        for u in map(float,w[3:]):
            m=on(X(u,float(w[2])))
            if m: G.setdefault(m[1],[]).append((m[2],m[3]))
        for i,q in G.items():
            for s,v in sorted(q): o.append('CAR %d %.2f  %.1f'%(i,v,s))
open(OUT,'w',newline='\n').write('\n'.join(o)+'\n'); print(sum(x.startswith('ROW') for x in o),'strips',sum(x.startswith('CAR') for x in o),'cars')
