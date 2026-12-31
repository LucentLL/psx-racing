# dashcount.py STRIPS_IN OUT.json REPORT.tsv : all broken lines of one direction share ONE count between two crossings (owner, 12-31: "why dashed lines aren't lined up").
# The count runs along the middle of the block (not along each line, so it stays square across the road in a curve), its start is read from the photo over all lines of that direction together. Dotted lines the same way, 3 ft / 9 ft.
# Every item with style broken or dots gets  "dashes": [[[x,z],[x,z]], ...]  = the painted pieces, start and end in world metres. pts stay as they are.
import sys,json,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import numpy as np,roadline as RL; from scipy.spatial import cKDTree; from scipy.ndimage import gaussian_filter1d as GF; from shapely import STRtree,LineString
FT=.3048; STY=dict(broken=(10*FT,40*FT,1.5),dots=(3*FT,12*FT,.45)); PHOTO=os.environ.get('PHOTO','1')=='1'
J=json.load(open(A[0])); [o.pop('dashes',None) for o in J]
class L: pass
B=[]
for i,o in enumerate(J):
    if o['style'] not in STY or len(o['pts'])<2: continue
    p=np.array(o['pts'],float); p=p[np.r_[True,np.hypot(*np.diff(p,axis=0).T)>.01]]
    if len(p)<2: o['dashes']=[]; continue
    l=L(); l.i=i; l.o=o; l.k=RL.cum(p); l.p=p; l.len=l.k[-1]; l.s=np.r_[np.arange(0,l.len,1.),l.len]; l.q=RL.at(p,l.k,l.s); t=RL.at(p,l.k,np.minimum(l.s+3,l.len))-RL.at(p,l.k,np.maximum(l.s-3,0)); l.t=t/np.maximum(np.hypot(*t.T),1e-9)[:,None]; l.y=o['col']=='y'; B.append(l)
if not B: json.dump(J,open(A[1],'w')); print('no broken or dotted line'); sys.exit(0)
# who belongs together: same direction, side by side within 5.2 m, no yellow line between
YL=[LineString(o['pts']) for o in J if o['col']=='y' and len(o['pts'])>1 and o['kind'] in('yellow','yellow turn lane line') or o['col']=='y' and o['style'] in('solid','double') and len(o['pts'])>1]; YT=STRtree(YL) if YL else None
Q=np.concatenate([l.q for l in B]); T=np.concatenate([l.t for l in B]); W=np.concatenate([np.full(len(l.q),n) for n,l in enumerate(B)]); tr=cKDTree(Q); par=list(range(len(B)))
def root(a):
    while par[a]!=a: par[a]=par[par[a]]; a=par[a]
    return a
pr=tr.query_pairs(5.4,output_type='ndarray'); pr=pr[W[pr[:,0]]!=W[pr[:,1]]]; d=Q[pr[:,1]]-Q[pr[:,0]]; t=T[pr[:,0]]; al=np.abs((d*t).sum(1)); la=np.abs(d[:,1]*t[:,0]-d[:,0]*t[:,1]); yl=np.array([l.y for l in B]); dt=(T[pr[:,0]]*T[pr[:,1]]).sum(1); ye=yl[W[pr[:,0]]]|yl[W[pr[:,1]]]; ok=(al<.8)&(la<5.2)&np.where(ye,np.abs(dt)>.9,dt>.9); pr=pr[ok]; la=la[ok]
white=~yl[W[pr[:,0]]]&~yl[W[pr[:,1]]]; n0=collections=None
if YT is not None and len(pr):
    a,b=Q[pr[:,0]],Q[pr[:,1]]; e=(b-a)*(.12/np.maximum(np.hypot(*(b-a).T),.3))[:,None]; G=[LineString([u,v]) for u,v in zip(a+e,b-e)]; hit=np.zeros(len(pr),bool); hit[np.unique(YT.query(G,predicate='intersects')[0])]=True
else: hit=np.zeros(len(pr),bool)
votes={}
for (a,b),w,h,x in zip(pr,white,hit,la):
    if w: k=(min(W[a],W[b]),max(W[a],W[b])); v=votes.setdefault(k,[0,0]); v[int(h)]+=1
for (a,b),(free,cut) in votes.items():
    if free>=2 and free>cut: par[root(a)]=root(b)
near={}   # a broken yellow line of a turn lane in the middle goes with the lanes on its own side: the nearest white one
for (a,b),x in zip(pr,la):
    for m,n in((W[a],W[b]),(W[b],W[a])):
        if yl[m] and not yl[n]: near.setdefault(m,{}).setdefault(root(n),[]).append(x)
for m,c in near.items(): par[root(m)]=min(c,key=lambda k:np.mean(c[k]))
G={}
for n in range(len(B)): G.setdefault(root(n),[]).append(B[n])
for g in G.values():   # a yellow line drawn against its lanes is turned round for the count
    w=[l for l in g if not l.y]
    if not w: continue
    q=np.concatenate([l.q for l in w]); t_=np.concatenate([l.t for l in w]); k_=cKDTree(q)
    for l in g:
        if l.y and np.median((l.t*t_[k_.query(l.q)[1]]).sum(1))<0: l.p=l.p[::-1]; l.k=RL.cum(l.p); l.q=RL.at(l.p,l.k,l.s); l.t=-RL.at(l.t[::-1],l.len-l.s[::-1],l.s)
class Base:   # the line the count runs along
    def __init__(s,ls):
        ls=sorted(ls,key=lambda l:-l.len); P=ls[0].q; rest=ls[1:]; go=True
        while go:
            go=False
            for l in rest:
                for end in(1,0):
                    X,q=(P,l.q) if end else (P[::-1],l.q[::-1]); t=X[-1]-X[-min(len(X),8)]; t/=max(np.hypot(*t),1e-9); v=q-X[-1]; f=v@t; n=np.array([-t[1],t[0]]); g=np.flatnonzero((f>.5)&(np.abs(v@n)<60)); g=g[g>=(np.flatnonzero(f<=.5).max()+1 if (f<=.5).any() else 0)]
                    if len(g)<3 or f[g].max()<1.5 or f[g[0]]>40: continue
                    u=np.gradient(q[g],axis=0); u/=np.maximum(np.hypot(*u.T),1e-9)[:,None]; d=v[g[0]]@n; X=np.r_[X,q[g]-np.c_[-u[:,1],u[:,0]]*d]; P=X if end else X[::-1]; go=True
        k=RL.cum(P); m=np.arange(0,k[-1]+.01,1.); P=RL.at(P,k,m); s.P=np.c_[GF(P[:,0],4,mode='nearest'),GF(P[:,1],4,mode='nearest')] if len(P)>12 else P; s.k=RL.cum(s.P); t=np.gradient(s.P,axis=0); s.t=t/np.maximum(np.hypot(*t.T),1e-9)[:,None]; s.tr=cKDTree(s.P)
    def u(s,x): j=s.tr.query(x)[1]; return s.k[j]+((x-s.P[j])*s.t[j]).sum(1)
def signal(l):   # how bright the paint is along a line, every 0.25 m, 0..1 (as in snapline.py: brighter than what lies beside it on both sides, cars go out by the limit)
    import lapview as V; V.PX=4; s=np.arange(.125,l.len,.25); c=RL.at(l.p,l.k,s); t=np.c_[np.interp(s,l.s,l.t[:,0]),np.interp(s,l.s,l.t[:,1])]; n=np.c_[-t[:,1],t[:,0]]; o=np.arange(-1.2,1.201,.1); m=len(o); C=V.photo(c[None]+n[None]*o[:,None,None]).astype(float)
    g=C.mean(-1).T if not l.y else (.6*C[...,0]+.4*C[...,1]).T; g=g*100/np.maximum(GF(np.median(g,1),12,mode='nearest'),12)[:,None]; best=np.zeros((len(s),0))
    for j in range(8,m-8): r=g[:,j-1:j+2].mean(1)-np.maximum(g[:,j-5:j-2].mean(1),g[:,j+3:j+6].mean(1)); best=np.c_[best,r]
    best=np.clip(best,0,45)/45; w=GF(best,30,axis=0,mode='nearest'); return s,best[np.arange(len(s)),w.argmax(1)]
def phase(gr,base,sty):   # start of the count along the base line, slowly following the photo; returns nodes u, start there, how clear the photo shows it
    on,per,_=STY[sty]; U=[]; C=[]
    for l in gr:
        if l.o['style']!=sty or l.len<per*1.5 or not PHOTO: continue
        s,c=signal(l); U.append(np.interp(s,l.s,np.maximum.accumulate(base.u(l.q)))); C.append(c)
    if not U: return None
    U=np.concatenate(U); C=np.concatenate(C); win,step=(50.,20.) if sty=='broken' else (24.,12.); ds=.2 if sty=='broken' else .1; f=np.arange(0,per-1e-6,ds); x=np.arange(U.min(),max(U.max(),U.min()+1),step)+step/2; S=np.zeros((len(x),len(f)))
    for i,m in enumerate(x):
        k=np.abs(U-m)<win/2
        if k.sum()<per*4: continue
        a=(U[k][:,None]-f[None])%per; ins=a<on; c=C[k][:,None]; S[i]=(c*ins).sum(0)/np.maximum(ins.sum(0),1)-(c*~ins).sum(0)/np.maximum((~ins).sum(0),1)
    n=len(f); mv=2; J_=S[0].copy(); Bk=np.zeros((len(x),n),int)   # the start may drift by 0.4 m in 20 m: that much the spacing on the road itself differs
    for i in range(1,len(x)): Z=np.stack([np.roll(J_,-a)-.004*a*a for a in range(-mv,mv+1)]); b=Z.argmax(0); Bk[i]=b-mv; J_=Z[b,np.arange(n)]+S[i]
    j=int(J_.argmax()); path=[j]; mvs=[]
    for i in range(len(x)-1,0,-1): a=Bk[i][j%n]; mvs.append(-a); j=(j+a)%n; path.append(j)
    path=path[::-1]; seen=float(np.mean([S[i][q] for i,q in enumerate(path)])); y=np.zeros(len(x)); y[0]=f[path[0]]
    for i in range(1,len(x)): d=(path[i]-path[i-1]+n//2)%n-n//2; y[i]=y[i-1]+d*ds
    if len(y)>3: y=GF(y,1.,mode='nearest')
    return x,y,seen
R=[]; nd=0; todo=0
for gr in sorted(G.values(),key=lambda g:(g[0].o['road'],g[0].o['from_m'])):
    base=Base(gr); a0=min(base.u(l.q[:1])[0] for l in gr); st={}
    for sty in('broken','dots'):
        if not any(l.o['style']==sty for l in gr): continue
        ph=phase(gr,base,sty); on,per,mn=STY[sty]; read=ph is not None and ph[2]>(.045 if sty=='broken' else .04)
        if read: x,y,seen=ph
        else:   # nothing to read (shade, trees, worn off): the count starts with a line where the block starts; dots with the first long line
            x=np.array([0.]); z=st.get('broken'); y=np.array([a0 if z is None else z[0]+np.ceil((a0-z[0])/(40*FT))*40*FT]); seen=ph[2] if ph else 0.
        n=np.arange(np.floor((-30-y.min())/per)-1,np.ceil((base.k[-1]+30-y.min())/per)+2); u=n*per+y[0]; u=n*per+np.interp(u,x,y); st[sty]=(u[np.argmin(np.abs(u-a0))],); cnt=0
        for l in gr:
            if l.o['style']!=sty: continue
            v=np.maximum.accumulate(base.u(l.q)+np.arange(len(l.q))*1e-7); D=[]
            for c in u[(u+on>v[0])&(u<v[-1])]:
                s0,s1=np.interp([max(c,v[0]),min(c+on,v[-1])],v,l.s)
                if s1-s0>=mn: D.append(np.round(RL.at(l.p,l.k,np.array([s0,s1])),2).tolist())
            l.o['dashes']=D; cnt+=len(D); nd+=len(D); todo+=not D
        R.append((gr[0].o['road'][-40:],min(l.o['from_m'] for l in gr),max(l.o['to_m'] for l in gr),sty,sum(l.o['style']==sty for l in gr),cnt,'photo' if read else 'block start','%.3f'%seen,'%.1f'%np.ptp(y)))
# proof: how far a painted piece stands from the nearest one of the line beside it, along the road
off=[]
for gr in G.values():
    for sty in STY:
        M=[(n,np.mean(d,0),np.subtract(*d[::-1])) for n,l in enumerate(gr) if l.o['style']==sty and not l.y for d in l.o['dashes'] if np.hypot(*np.subtract(*d))>STY[sty][0]*.95]
        if len(M)<2: continue
        X=np.array([m[1] for m in M]); N=np.array([m[0] for m in M]); D=np.array([m[2] for m in M]); D/=np.hypot(*D.T)[:,None]; t=cKDTree(X)
        for a,b in t.query_pairs(4.6):
            if N[a]!=N[b] and abs((X[b]-X[a])@np.array([-D[a][1],D[a][0]]))>1.5: v=abs((X[b]-X[a])@D[a])%STY[sty][1]; off.append(min(v,STY[sty][1]-v))
AR=[(np.array(o['pts'][0]),np.array(o['dir'])) for o in J if o['kind']=='arrow']; bad=[]
if AR:   # does a line run the way the arrows beside it point
    at=cKDTree([a[0] for a in AR])
    for l in B:
        if l.y: continue
        d,k=at.query(l.q); g=d<2.3; v=[(l.t[i]@AR[k[i]][1]) for i in np.flatnonzero(g)]
        if v and np.mean(np.array(v)<0)>.6: bad.append((l.o['road'][-30:],l.o['kind'],l.o['from_m']))
json.dump(J,open(A[1],'w'))
with open(A[2],'w') as f: f.write('road\tfrom\tto\tstyle\tlines\tpieces\tstart from\tclear\tdrift m\n'); [f.write('\t'.join(map(str,r))+'\n') for r in R]
k=[r for r in R if r[3]=='broken']; print(len(B),'broken or dotted lines in',len(G),'groups,',nd,'pieces;',sum(r[6]=='photo' for r in k),'of',len(k),'counts of broken lines read from the photo, dots',sum(r[6]=='photo' for r in R if r[3]=='dots'),'of',sum(r[3]=='dots' for r in R),'; lines without a piece',todo)
off=np.array(off) if off else np.zeros(1); print('side by side: median %.2f m, 95%% %.2f, worst %.2f, over 0.5 m: %d of %d'%(np.median(off),np.percentile(off,95),off.max(),(off>.5).sum(),len(off))); print('lines against the arrows beside them:',len(bad),bad[:8])
