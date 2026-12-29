# rimyel.py TILEDIR CITY TRACEDIR [PLAN OUT] : the yellow at the rim of every traced place: where the traced line ends (v) and where the game's own line goes on outside (from finished tiles).
# With PLAN OUT the cross section (S) of the street piece outside is moved so that both meet at the rim; the move fades out over 55 m, across plain joints too.
import sys,os,re,struct,zlib; A=sys.argv[1:]; TD,CT,D=A[:3]; os.environ['PAINT_ZONES']=D; sys.path.insert(0,'.')
SRC=open('C:/Users/mcgee/PSXWork/medians145/cs/yelstep.py').read().split('\nfs=[')[0]; sys.argv=['x',TD]; exec(SRC)
stripes_=stripes; sys.argv=['x']; TD,CT,D=A[:3]
from street import *; import paintzones as Z
c=City(CT); FADE=55.
def lines():
    for f in sorted({z['file'] for z in Z.ZONES.values()}):
        p=D+'/%s.txt'%f
        if not os.path.exists(p): continue
        fr=None
        for q in open(p,encoding='utf-8'):
            t=q.split('#')[0].split()
            if not t: continue
            if t[0]=='frame': fr=t[1]
            elif t[0] in('Y2','Y1','YB') and 'fix' not in t: yield fr,t[0],np.array([[float(x) for x in w.split(',')] for w in t[1:] if re.match(r'-?[\d.]+,-?[\d.]+$',w)])
def inside(p,skip=None):
    for k,z in Z.ZONES.items():
        O,d,n=Z.frame(k); u=(p-O)@d; v=(p-O)@n
        for r in z['road']:
            if (k,id(r))==skip: continue
            r=np.array([x[:3] for x in r],float)
            if r[0,0]<u<r[-1,0] and np.interp(u,r[:,0],r[:,1])<v<np.interp(u,r[:,0],r[:,2]): return k
    return None
cache={}
def built(p,d,n,vt,u0,u1):   # the game's yellow between u0 and u1 of the frame through p
    q=p+d*(u0+u1)/2; S=[]
    for X in range(int((q[0]-12)//256),int((q[0]+12)//256)+1):
        for Y in range(int((q[1]-12)//256),int((q[1]+12)//256)+1):
            f='%s/t%d_%d.bin'%(TD,X,Y)
            if f not in cache: cache[f]=stripes_(f) if os.path.exists(f) else None
            if cache[f] is not None: S.append(cache[f])
    if not S: return None
    S=np.concatenate(S); a=(S[:,[0,2]]-p); b=(S[:,[3,5]]-p); ua,va,ub,vb=a@d,a@n,b@d,b@n; L=np.hypot(ub-ua,vb-va); k=(np.minimum(ua,ub)<u1)&(np.maximum(ua,ub)>u0)&(np.abs((va+vb)/2-vt)<1.3)&(L>.05); k&=np.abs(vb-va)<.12*np.abs(ub-ua)
    if not k.any(): return ()
    ua,va,ub,vb=ua[k],va[k],ub[k],vb[k]; m=(vb-va)/(ub-ua); um=(ua+ub)/2; w=L[k]; g=np.average(m,weights=w); r=(va+vb)/2-g*um   # carried back to the rim
    return np.average(r,weights=w),r.min(),r.max(),g
R={}
for fr,kind,P in lines():
    O,d,n=Z.frame(fr); u=P[:,0]; o=np.argsort(u); P=P[o]
    for ri,r in enumerate(Z.ZONES[fr]['road']):
        for e,sg in((r[-1][0],1),(r[0][0],-1)):
            far=P[-1] if sg>0 else P[0]
            if (far[0]-e)*sg<-2.6 or (P[0][0]>e-3 if sg>0 else P[-1][0]<e+3): continue
            i=np.argsort(abs(P[:,0]-(e-sg*6)))[:1]; v=float(np.interp(e,P[:,0],P[:,1])); g=(v-float(np.interp(e-sg*8,P[:,0],P[:,1])))/8*sg
            if (far[0]-e)*sg<0: v+=g*(e-far[0])
            p=O+d*e; z=inside(O+d*(e+sg*1.5)+n*v)
            b=built(p,d,n,v+g*sg*2,.4,4.5) if sg>0 else built(p,d,n,v-g*sg*2,-4.5,-.4)
            R.setdefault((fr,ri,sg,float(e)),[]).append((kind,v,z,b))
def piece(p,d):
    best=None
    for i,Q in c.P.items() if isinstance(c.P,dict) else enumerate(c.P):
        if Q is None or np.min(np.hypot(*(Q-p).T))>160: continue
        a=Q[:-1]; v=Q[1:]-a; L2=(v*v).sum(1)+1e-9; t=np.clip(((p-a)*v).sum(1)/L2,0,1); x=a+v*t[:,None]; h=np.hypot(*(x-p).T); j=h.argmin(); w=v[j]/np.sqrt(L2[j])
        if h[j]<9 and abs(w@d)>.94 and (best is None or h[j]<best[0]): best=(float(h[j]),i,float(cum(Q)[j]+t[j]*np.sqrt(L2[j])),float(np.sign(w@d)))
    return best
MV=[]
for (fr,ri,sg,e),q in sorted(R.items()):
    O,d,n=Z.frame(fr)
    z=next((x[2] for x in q if x[2]),None)
    if z: print('%-5s u%7.1f joins place %-4s'%(fr,e,z),' '.join('%s v%.2f built outside %s'%(k,v,'%+.2f'%(b[0]-v) if b else '-') for k,v,_,b in q)); continue
    D1=[b[0]-v for k,v,_,b in q if b]
    if len(D1)>1 and max(D1)-min(D1)>.3: D1=[min(D1,key=abs)]      # two traced pairs, one built outside: the nearer one goes on, the other ends at the rim
    pc=piece(O+d*(e+sg*2),d)
    print('%-5s u%7.1f piece %s'%(fr,e,pc and '%d s %.0f of %.0f'%(pc[1],pc[2],cum(c.P[pc[1]])[-1])),' '.join('%s v%.2f built outside %s'%(k,v,'%+.2f (%.0f in, bend %.1f deg)'%(b[0]-v,abs(b[0]-v)/.0254,np.degrees(np.arctan(b[3]))) if b else ('none' if b==() else 'no tile')) for k,v,_,b in q))
    if D1 and pc and abs(np.mean(D1))>.012: MV.append((fr,e,pc,sg,-float(np.mean(D1))))
for q in os.environ.get('JOINTS','').split(';'):      # JOINTS="T6w,98.1,1.0;..": a joint of two plain pieces outside a place, where the game's own yellow steps: the outer piece takes the inner one's line
    if not q: continue
    fr,u,v=q.split(','); u=float(u); v=float(v); O,d,n=Z.frame(fr); sg=1 if u>0 else -1; p=O+d*u
    A1,B1=(built(p,d,n,v,-4.5,-.4),built(p,d,n,v,.4,4.5)) if sg>0 else (built(p,d,n,v,.4,4.5),built(p,d,n,v,-4.5,-.4)); pc=piece(O+d*(u+sg*2)+n*v,d); at=lambda b:b[0]+(b[3] if len(b)>3 else 0)*0
    print('joint',q,'inside',A1,'outside',B1,'piece',pc)
    if A1 and B1 and pc: MV.append((fr,u,pc,sg,float(A1[0]-B1[0])))
print(len(R),'rims with yellow;',len(MV),'moves to make')
if len(A)>3:
    l=Lanes(A[3]); T={}
    nb={}
    for i,E in enumerate(c.E):
        for x in(E['a'],E['b']): nb.setdefault(x,[]).append(i)
    def move(i,s,way,dv,done):   # dv: to the left of the piece's own direction, at s, fading in the direction way
        L=cum(c.P[i])[-1]; T.setdefault(i,[]).append((s,way,dv,done)); left=(L-s) if way>0 else s
        if done+left<FADE:
            x=c.E[i]['b'] if way>0 else c.E[i]['a']; o=[j for j in nb[x] if j!=i]
            if len(o)==1: j=o[0]; f=c.E[j]['a']==x; same=f==(way>0); move(j,0. if f else cum(c.P[j])[-1],1 if f else -1,dv if same else -dv,done+left)
    for fr,e,(h,i,s,w),sg,dv in MV: move(i,s,1 if sg*w>0 else -1,dv*w,0.)
    ids=[]
    for i,q in T.items():
        L=cum(c.P[i])[-1]; k=l.get(i,L); K=k[~np.isnan(k[:,3])]; s=np.unique(np.r_[0,np.arange(2.5,L,2.5),L]); S=np.interp(s,K[:,0],K[:,3])
        for s0,way,dv,done in q:
            x=(s-s0)*way; t=np.where(x>=0,np.clip((x+done)/FADE,0,1),np.where(done>0,1,np.clip(-x/25,0,1))); S=S+dv*(1-t*t*(3-2*t))
        side=lambda j:[(r[0],r[j]) for r in k if r[j]==r[j]] or None
        l.put(i,L,np.c_[s,S],side(1),side(2),step=5.); ids.append(i); print('moved',i,' '.join('s%.0f %+.2f'%(a,b) for a,_,b,_ in q))
    rule_add(l,ids); l.write(A[4])
