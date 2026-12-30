import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# mid2tr.py TSV NAME CITY PLAN PIECE,PIECE.. [PIECE,..] : the machine reading of a stretch between crossings (MEDIANS, from_medians/midblock) as a trace like the places' own: one trace file NAME.txt (frames NAMEa, NAMEb ..), its areas (zones.json) and car lanes (tracks.txt),
# written into PAINT_ZONES. Every group of pieces = one roadway in the order in which it runs (a half of a divided road is a group of its own). Where a traced place lies, its trace counts: areas and lines end at its area.
import sys,os,json,math; TSV,NM,CT,PL,*GR=sys.argv[1:]; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import paintzones as Z
DIR=os.environ['PAINT_ZONES']; J=json.load(open(DIR+'/zones.json')); J={k:v for k,v in J.items() if v['file']!=NM}; c=City(CT); l=Lanes(PL); LG=float(os.environ.get('LG','150'))
def poly(k):
    o,d,n=np.array(J[k]['at'],float),math.radians(J[k]['heading']),0; e=np.array([math.cos(d),math.sin(d)]); m=np.array([-e[1],e[0]]); R=[]
    for r in J[k]['road']: r=np.array(r,float); P=np.r_[r[:,[0,1]],r[::-1][:,[0,2]]]; R.append(o+e*P[:,:1]+m*P[:,1:])
    return R
PO=[(k,W,W.min(0),W.max(0)) for k in J for W in poly(k)]
def inside(Q):   # points in the area of any traced place
    Q=np.atleast_2d(Q); I=np.zeros(len(Q),bool)
    for k,W,a,b in PO:
        s=((Q>=a)&(Q<=b)).all(1)
        if not s.any(): continue
        q=Q[s]; J_=np.zeros(len(q),bool)
        for (x1,y1),(x2,y2) in zip(W,np.roll(W,-1,0)): J_^=((y1>q[:,1])!=(y2>q[:,1]))&(q[:,0]<(x2-x1)*(q[:,1]-y1)/((y2-y1) or 1e-9)+x1)
        I[np.flatnonzero(s)[J_]]=True
    return I
LN={}; 
for r in open(TSV,encoding='utf-8'):
    t=r.rstrip('\n').split('\t')
    if t[0]=='LINE': LN.setdefault(int(t[1]),[]).append((int(t[2]),t[3],np.array([[float(a) for a in w.split(':')[:2]] for w in t[6].split()]),[w.split(':')[2] for w in t[6].split()]))
AR=[r.split('\t') for r in open(TSV,encoding='utf-8') if r.startswith('ARROW')]
OUT=[]; TK=[]; fi=0
for g in GR:
    ids=[int(x) for x in g.split(',')]; pos={}; S0=0.; C=[]; E=[]
    for j,i in enumerate(ids):   # direction of the piece in the run
        nx=ids[j+1] if j+1<len(ids) else None; pv=ids[j-1] if j else None; e=c.E[i]
        f=(e['b'] in (c.E[nx]['a'],c.E[nx]['b'])) if nx is not None else (e['a'] in (c.E[pv]['a'],c.E[pv]['b']))
        L=cum(c.P[i])[-1]; pos[i]=(S0,f,L); K=l.get(i,L); w=c.E[i]['width']/2 if 'width' in c.E[i] else 7.
        for s in np.r_[np.arange(0,L,2.5),L]:
            q=at(c.P[i],[s])[0]; t=tan(c.P[i],s); n=np.array([-t[1],t[0]]); m=np.isfinite(K[:,1]); a=np.interp(s,K[m,0],K[m,1]) if m.any() else w; m=np.isfinite(K[:,2]); b=np.interp(s,K[m,0],K[m,2]) if m.any() else w
            x=S0+(s if f else L-s); C.append((x,*(q))); E.append((x,*((q+n*a) if f else (q-n*b)),*((q-n*b) if f else (q+n*a))))
        S0+=L
    C=np.array(sorted(C)); E=np.array(sorted(E))
    # the lines in city coordinates, one per number and kind, over the joints of the pieces
    seg=[]
    for i in ids:
        s0,f,L=pos[i]
        for no,kd,P,st in LN.get(i,[]):
            q=at(c.P[i],P[:,0]); t=np.array([tan(c.P[i],s) for s in P[:,0]]); q=q+np.c_[-t[:,1],t[:,0]]*P[:,1:]; x=s0+(P[:,0] if f else L-P[:,0]); k=kd if f else kd.replace('on the right','on the X').replace('on the left','on the right').replace('on the X','on the left'); a=np.c_[x,q]; h=np.array([w=='hidden' for w in st]); 
            if not f: a=a[::-1]; h=h[::-1]
            seg.append([no,k,a,h])
    seg.sort(key=lambda z:(z[0],z[1],z[2][0,0])); L2=[]
    for z in seg:
        if L2 and L2[-1][0]==z[0] and L2[-1][1]==z[1] and -3<z[2][0,0]-L2[-1][2][-1,0]<5: k=z[2][:,0]>L2[-1][2][-1,0]+.8; L2[-1][2]=np.r_[L2[-1][2],z[2][k]]; L2[-1][3]=np.r_[L2[-1][3],z[3][k]]
        else: L2.append(z)
    # frames of up to LG m, their areas = the paved width outside the traced places
    n=max(1,int(np.ceil(S0/LG))); cut_=[S0*k/n for k in range(n+1)]; FR=[]
    for k in range(n):
        a,b=cut_[k],cut_[k+1]; p,q=[np.array([np.interp(x,C[:,0],C[:,1]),np.interp(x,C[:,0],C[:,2])]) for x in (a,b)]; o=(p+q)/2; hd=math.degrees(math.atan2(*(q-p)[::-1])); nm=NM+'abcdefghijklmnopqrstuvwxyz'[fi]; fi+=1
        e=np.array([math.cos(math.radians(hd)),math.sin(math.radians(hd))]); m=np.array([-e[1],e[0]]); X=E[(E[:,0]>=a-8)&(E[:,0]<=b+8)]; lo=np.c_[(X[:,1:3]-o)@e,(X[:,1:3]-o)@m]; hi=np.c_[(X[:,3:5]-o)@e,(X[:,3:5]-o)@m]
        top,bot=(lo,hi) if lo[:,1].mean()>hi[:,1].mean() else (hi,lo); top=top[np.argsort(top[:,0])]; bot=bot[np.argsort(bot[:,0])]; H=np.hypot(*(q-p))/2; road=[]; cur=[]; last=None
        for u in np.arange(-H,H+.01,1.):
            vt=np.interp(u,*top.T); vb=np.interp(u,*bot.T); v=np.arange(vb,vt+.01,.25); fr=~inside(o+e*u+m*v[:,None])
            if fr.any():   # the longest free run
                w=np.flatnonzero(np.diff(np.r_[0,fr.astype(int),0])); r=max(zip(w[::2],w[1::2]),key=lambda z:z[1]-z[0]); ok=r[1]-r[0]>4
            else: ok=False
            if ok: cur.append([round(float(u),2),round(float(v[r[0]]),2),round(float(v[r[1]-1]),2)])
            if (not ok or u+1>H) and cur:
                if cur[-1][0]-cur[0][0]>3:   # thin out: 10 m where the edges run straight
                    A=np.array(cur); keep=[0]; 
                    for t_ in range(1,len(A)):
                        s_=keep[-1]; 
                        if t_==len(A)-1: keep.append(t_); break
                        w_=A[s_:t_+2]; bad=max(abs(np.interp(w_[:,0],[w_[0,0],w_[-1,0]],[w_[0,z],w_[-1,z]])-w_[:,z]).max() for z in (1,2))
                        if bad>.12 or A[t_+1,0]-A[s_,0]>12: keep.append(t_)
                    road.append(A[keep].tolist())
                cur=[]
        if road: J[nm]=dict(file=NM,at=[round(float(x),2) for x in o],heading=round(hd,3),road=road); FR.append((nm,o,e,m,a,b))
    if not FR: print('nothing free in',g); continue
    fo=lambda x: min(FR,key=lambda f:max(f[4]-x,x-f[5],0))
    KN={'yellow double':'Y2','yellow solid':'Y1','white solid':'W1','white dashes':'WB','white dots':'WD','yellow dashes':'YB'}
    for no,k,A,h in L2:
        fr=~inside(A[:,1:]); w=np.flatnonzero(np.diff(np.r_[0,fr.astype(int),0]))
        for r0,r1 in zip(w[::2],w[1::2]):
            q=A[r0:r1]
            if q[-1,0]-q[0,0]<2.5: continue
            nm,o,e,m,_,_=fo(q[:,0].mean()); P=np.c_[(q[:,1:]-o)@e,(q[:,1:]-o)@m]; Lq=q[-1,0]-q[0,0]
            def put(kk,P,x=''): 
                d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; g_=[0]+[y for y in range(1,len(P)-1) if y%3==0 and len(P)-1-y>1]+[len(P)-1]; OUT.append((nm,'%s  %s%s   # line %d, m %.0f-%.0f'%(kk,' '.join('%.2f,%.2f'%tuple(P[y]) for y in g_),x,no,q[0,0],q[-1,0])))
            if k.startswith('yellow solid + dashed'): d=np.gradient(P,axis=0); d/=np.hypot(*d.T)[:,None]; N=np.c_[-d[:,1],d[:,0]]*.11*(1 if 'left' in k else -1); put('Y1',P-N); put('YB',P+N,' n=%d'%max(1,round((Lq+9.14)/12.19)))
            else:
                kk=KN[k]; put(kk,P,' n=%d'%max(1,round((Lq+9.14)/12.19)) if kk=='WB' else ' n=%d'%max(2,round((Lq+1.7)/2.44)) if kk=='WD' else '')
    for t in AR:
        i=int(t[1]); 
        if i not in pos: continue
        s,off=float(t[2]),float(t[3]); s0,f,L=pos[i]; q=at(c.P[i],[s])[0]; tg=tan(c.P[i],s); q=q+np.array([-tg[1],tg[0]])*off
        if inside(q)[0]: continue
        nm,o,e,m,_,_=fo(s0+(s if f else L-s)); d=tg*(-1 if 'oncoming' in t[4] else 1); two='two-way' in t[4]
        OUT.append((nm,'AR %.2f,%.2f dir=%.0f kind=%s%s'%((q-o)@e,(q-o)@m,math.degrees(math.atan2(d@m,d@e))%360,'L','   # '+t[4] if two else '')))
    # car lanes: between two neighbor lines, or beside the outer one
    one=[c.E[i]['oneway'] for i in ids]; T=[]
    for x in np.arange(2,S0-1,4.):
        p=np.array([np.interp(x,C[:,0],C[:,1]),np.interp(x,C[:,0],C[:,2])]); i=next((i for i in ids if pos[i][0]<=x<=pos[i][0]+pos[i][2]),ids[-1]); s0,f,L=pos[i]; t=tan(c.P[i],(x-s0) if f else L-(x-s0))*(1 if f else -1); n=np.array([-t[1],t[0]])
        W=[]
        for no,k,A,h in L2:
            if A[0,0]-7<=x<=A[-1,0]+7: q=np.array([np.interp(x,A[:,0],A[:,1]),np.interp(x,A[:,0],A[:,2])]); W.append(((q-p)@n,k))
        Lf=(np.array([np.interp(x,E[:,0],E[:,1]),np.interp(x,E[:,0],E[:,2])])-p)@n; Rt=(np.array([np.interp(x,E[:,0],E[:,3]),np.interp(x,E[:,0],E[:,4])])-p)@n; W.sort(reverse=True); V=[(max(Lf,Rt),'edge')]
        for w in W:
            if abs(w[0]-V[-1][0])>.6: V.append(w)
            elif V[-1][1]=='edge': V[-1]=(V[-1][0],'edge')
        V.append((min(Lf,Rt),'edge')); ye=[v for v,k in V if k.startswith('yellow')]; mid=(max(ye)+min(ye))/2 if ye else None
        for (a,ka),(b,kb) in zip(V,V[1:]):
            wd=a-b
            if ka.startswith('yellow') and kb.startswith('yellow') and wd>1: continue
            if ka=='edge' and kb=='edge' or wd<2.45: continue
            m_=(a+b)/2 if wd<4.3 else (b+1.75 if ka=='edge' else a-1.75 if kb=='edge' else None)
            if m_ is None: continue
            ow=c.E[i]['oneway']; dr=(1 if f else -1) if ow else (0 if mid is None else (-1 if m_>mid else 1))
            if dr: T.append((x,p+n*m_,dr,m_))
    tr=[]
    for x,q,dr,m_ in T:
        b=[z for z in tr if z[0]==dr and 0<x-z[1][-1][0]<=30 and np.hypot(*(z[1][-1][1]-q))<(x-z[1][-1][0])+.9 and abs(z[2]-m_)<1.1+.02*(x-z[1][-1][0])]
        if b: z=min(b,key=lambda z:(x-z[1][-1][0],abs(z[2]-m_))); z[1].append((x,q)); z[2]=m_
        else: tr.append([dr,[(x,q)],m_])
    for z in tr:
        X=[(x,q) for x,q in z[1] if not inside(q)[0]]
        if len(X)<4: continue
        nm,o,e,m,_,_=fo(np.mean([x for x,_ in X])); P=np.array([((q-o)@e,(q-o)@m) for _,q in X]); P=P if z[0]>0 else P[::-1]; g_=[0]+list(range(2,len(P)-2,3))+[len(P)-1]; TK.append('%s %s%d: %s'%(nm,'E' if z[0]>0 else 'W',len(TK)+1,' '.join('%.1f,%.2f'%tuple(P[y]) for y in g_)))
json.dump(J,open(DIR+'/zones.json','w'),indent=0); 
with open(DIR+'/%s.txt'%NM,'w',encoding='utf-8',newline='\n') as f:
    f.write('# %s, machine reading of MEDIANS (%s), made by mid2tr.py. photo shift: applied\n'%(NM,os.path.basename(TSV))); last=None
    for nm,r in sorted(OUT,key=lambda q:q[0]):
        if nm!=last: f.write('frame %s\n'%nm); last=nm
        f.write(r+'\n')
o=[r for r in open(DIR+'/tracks.txt').read().split('\n') if not r.startswith(NM)]; open(DIR+'/tracks.txt','w',newline='\n').write('\n'.join(o).rstrip('\n')+'\n'+'\n'.join(TK)+'\n'); print('frames',[k for k in J if J[k]['file']==NM],'items',len(OUT),'car lanes',len(TK))
