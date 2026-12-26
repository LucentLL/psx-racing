# plan_bytes.py out.bytes traces/MC.txt traces/LR.txt ... : traces -> charlotte_paintplan.bytes (PPLN v1: zones, shapes, lines, lane middles, stop bars).
# PAINT_ZONES=folder with zones.json (paintzones.py); tracks.txt beside the first trace = the middle of every traffic lane, in driving direction
import sys,struct,math,numpy as np, paintplan as pp, paintzones as Z
H=.06      # half a line's width as the game draws it (0.12 m)
ZONES={p:[(k,S) for k,v in Z.ZONES.items() if v['file']==p for S in v['road']] for p in {v['file'] for v in Z.ZONES.values()}}
def simplify(P,e=.006):
    k=[0,len(P)-1]
    def go(a,b):
        if b-a<2: return
        d=P[b]-P[a]; l=np.hypot(*d); q=P[a+1:b]-P[a]; r=np.abs(q[:,0]*d[1]-q[:,1]*d[0])/l if l>1e-9 else np.hypot(*q.T); i=int(r.argmax())
        if r[i]>e or l>40: i=i if r[i]>e else (b-a)//2-1; k.append(a+1+i); go(a,a+1+i); go(a+1+i,b)
    go(0,len(P)-1); return P[sorted(set(k))]
def strips(P,off,h,col):
    P=simplify(P); N=pp.normals(P) if len(P)>2 else np.repeat([[-(P[1]-P[0])[1],(P[1]-P[0])[0]]]/np.hypot(*(P[1]-P[0])),2,0)
    if len(P)>2:      # miter
        T=np.diff(P,axis=0); T/=np.hypot(*T.T)[:,None]; L=np.c_[-T[:,1],T[:,0]]; N=np.empty_like(P); N[0]=L[0]; N[-1]=L[-1]
        for i in range(1,len(P)-1): m=L[i-1]+L[i]; m/=np.hypot(*m); N[i]=m/max(.5,m@L[i])
    s=0.; o=[]
    for i in range(len(P)-1):
        a,b=P[i]+N[i]*off,P[i+1]+N[i+1]*off; l=np.hypot(*(b-a)); d=(b-a)/l
        o.append((col,np.array([a+N[i]*h,b+N[i+1]*h,b-N[i+1]*h,a-N[i]*h]),a,d,h,s)); s+=l
    return o
def shape(col,q):
    q=np.asarray(q); E=[(np.hypot(*(q[(i+1)%len(q)]-q[i])),i) for i in range(len(q))]; l,i=max(E); d=(q[(i+1)%len(q)]-q[i])/l; n=np.array([-d[1],d[0]]); r=(q-q[i])@n; m=(r.min()+r.max())/2; return (col,q,q[i]+n*m,d,max(.02,(r.max()-r.min())/2),0.)
def items(it):
    k=it['kind']; X=it['xy']
    if k in pp.LINES:
        P=pp.smooth(X,.4 if 'lam' in it else 1.,it.get('lam')); col=int(k[0]=='Y'); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; L=s[-1]
        if k=='Y2': return strips(P,.12,H,1)+strips(P,-.12,H,1)
        if k in('WB','WD','YB'):
            h=H if k!='WD' else .08
            if 'dashes' in it: D=[tuple(map(float,w.split(':'))) for w in it['dashes'].split(',')]
            else:
                n=int(it['n']) if 'n' in it else 1; l=min(3.05 if k!='WD' else .9,L/n); g=(L-n*l)/(n-1) if n>1 else 0; l=L if n==1 else l; D=[(i*(l+g),i*(l+g)+l) for i in range(n)]
            return [x for a,b in D for x in strips(pp.cut(P,a,b),0,h,col)]
        return strips(P,0,H if k!='WW' else .1,col)
    return [shape(int(c=='Y'),q) for c,q in pp.polys(it)]
def clip(q,z):
    # convex polygon q by convex zone z (both anticlockwise)
    q=list(map(np.asarray,q))
    for i in range(len(z)):
        a=z[i]; d=z[(i+1)%len(z)]-a; o=[]
        for j in range(len(q)):
            p,r=q[j],q[(j+1)%len(q)]; sp=d[0]*(p-a)[1]-d[1]*(p-a)[0]; sr=d[0]*(r-a)[1]-d[1]*(r-a)[0]
            if sp>=0: o.append(p)
            if (sp>=0)!=(sr>=0): o.append(p+(r-p)*sp/(sp-sr))
        q=o
        if len(q)<3: return None
    return np.array(q)
def ccw(q): q=np.asarray(q); a=sum(q[i][0]*q[(i+1)%len(q)][1]-q[(i+1)%len(q)][0]*q[i][1] for i in range(len(q))); return (q if a>0 else q[::-1]),abs(a)/2
if __name__=='__main__':
    ZP=[]; SP=[]; rep=[]
    for fn in sys.argv[2:]:
        z=fn.replace('\\','/').split('/')[-1].split('.')[0]; zp=[]
        for fr,S in ZONES[z]:
            O,d,n=Z.frame(fr)
            for a,b in zip(S,S[1:]):
                if b[0]-a[0]<.1: continue
                zp.append(ccw([O+d*a[0]+n*a[1],O+d*b[0]+n*b[1],O+d*b[0]+n*b[2],O+d*a[0]+n*a[2]])[0])
        n0=len(SP); lost=0
        for it in pp.load(fn):
            for c,q,at,dr,h,v0 in items(it):
                got=0.; q,A=ccw(q); P=[]
                # whole inside one zone piece or in the union: kept whole; else clipped at the zone's end
                mids=[clip(q,w) for w in zp]; ar=[(ccw(m)[1] if m is not None else 0.) for m in mids]; got=sum(ar)
                if got>.995*A: P=[q]
                elif got>.02*A: P=[ccw(m)[0] for m,a in zip(mids,ar) if a>1e-4]
                else: lost+=1
                if got<.995*A and got>.02*A and sum(a>1e-4 for a in ar)>1 and got>.9*A: P=[q]
                for p in P: SP.append((c,p,at,dr,h,v0/12.192))
        ZP+=zp; rep.append('%s: %d zone pieces, %d shapes, %d outside'%(z,len(zp),len(SP)-n0,lost))
    b=struct.pack('<Ii',0x4E4C5050,1)
    for L in ([(0,p,p[0],np.array([1.,0.]),1.,0.) for p in ZP],SP):
        b+=struct.pack('<i',len(L))
        for c,p,at,dr,h,v0 in L: b+=struct.pack('<BB',len(p),c)+b''.join(struct.pack('<ff',*q) for q in p)+struct.pack('<ffffff',at[0],at[1],dr[0],dr[1],h,v0)
    LN=[]
    for fn in sys.argv[2:]:
        for it in pp.load(fn):
            if it['kind'] in ('Y2','Y1','W1','WB','WW') or it['kind']=='WD' and 'fix' not in it:
                X=simplify(pp.smooth(it['xy'],1.,it.get('lam')),.03)
                if np.hypot(*np.diff(X,axis=0).T).sum()>2.4: LN.append(X)
    b+=struct.pack('<i',len(LN))+b''.join(struct.pack('<i',len(X))+X.astype('<f4').tobytes() for X in LN); rep.append('lines %d'%len(LN))
    # the middle of every traffic lane in driving direction (final/tracks.txt), then the stop bars (two ends each)
    import os; TR=[]; tf=os.path.dirname(sys.argv[2])+'/tracks.txt'
    if os.path.exists(tf):
        for l in open(tf):
            if l[0]=='#' or not l.strip(): continue
            h,q=l.split(':',1); O,d,nn=Z.frame(h.split()[0]); q=np.array([list(map(float,w.split(','))) for w in q.split()]); X=pp.smooth(O+q[:,:1]*d+q[:,1:]*nn,1.,None); TR.append(simplify(X,.02))
    BA=[np.asarray(it['xy']) for fn in sys.argv[2:] for it in pp.load(fn) if it['kind']=='SB']
    for K in (TR,BA): b+=struct.pack('<i',len(K))+b''.join(struct.pack('<i',len(X))+np.asarray(X).astype('<f4').tobytes() for X in K)
    rep.append('lanes %d, stop bars %d'%(len(TR),len(BA)))
    open(sys.argv[1],'wb').write(b); print('\n'.join(rep),len(b))
