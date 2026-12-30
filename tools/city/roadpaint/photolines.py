# photolines.py PLAN_FOR_EDGES "STREET"|piece,piece OUT.tsv [step m] : place of the painted lines read from the photo itself, every 12 m (window 28 m). The lane positions of plan and game are NOT used.
# From outside come the number of lanes (reading of rd10; env NGAME=<ways.txt>: where nobody has read it, the number of today's game, marked n=game) and the pavement's edges (survey, from the plan).
# Where the plan has no edges: a solid yellow line on the left is the inner border, else a wide band around today's lanes (edges=loose).
# Yellow first (two-way pieces), as a smooth run along the piece; then white: bright narrow stripes, each window tried with small slopes; the n-1 lines of a direction are the set with the best stripes at lane distance (2.8 to 4.4 m); a smooth run of the straight lanes' lines decides.
# version 2 (12-29 19:10): one strip of photo per piece instead of one photo per window, six times faster; same rules.
import sys,os,time,collections,csv; PL,ST,OUT=sys.argv[1:4]; STEP=float(sys.argv[4]) if len(sys.argv)>4 else 12.; sys.argv=['x']; import streetnum as S,mos,isl,numpy as np
from street import at,tan,Lanes
from scipy.ndimage import map_coordinates,gaussian_filter1d,maximum_filter1d
T00=time.time(); c=S.city(); ids=[int(z) for z in ST.split(',')] if ST[0].isdigit() else [e['i'] for e in c.E if e['name']==ST and not e['link']]; A=S.mine(c,ids); pl=Lanes(PL); NG=os.environ.get('NGAME')
DV=.05; DS=.2; V=np.arange(-17,17.001,DV); KP=10.; WN=28.; SL=np.linspace(-.045,.045,13); R=[]; K=collections.Counter(); TT0=time.process_time()
def lat(i,P):
    G=np.array(c.P[i]); d=G[1:]-G[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; o=[]
    for p in P:
        t=np.clip(((p-G[:-1])*d).sum(1)/l**2,0,1); q=G[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); o.append((cu[k]+t[k]*l[k],(d[k][0]*(p-q[k])[1]-d[k][1]*(p-q[k])[0])/l[k]))
    o=np.array(o); return o if o[0,0]<=o[-1,0] else o[::-1]
GM=collections.defaultdict(list)
if NG:
    I=set(ids)
    for t,k,_,P in isl.ways(NG):
        if t=='L' and k[0] in I: GM[k[0],k[1]>0].append(lat(k[0],np.array(P,float)[::4] if len(P)>12 else np.array(P,float)))
def game(i,d,s): return sorted((float(np.interp(s,q[:,0],q[:,1])) for q in GM.get((i,d),[]) if q[0,0]-3<=s<=q[-1,0]+3),reverse=True)
def strip(i,L):   # the photo along the piece: [along DS][across DV] of three colors
    s=np.arange(DS/2,L,DS); P=np.array(at(c.P[i],s)); g=np.r_[np.arange(0,L,2.),L]; t=np.array([tan(c.P[i],z) for z in g]); t=np.c_[np.interp(s,g,t[:,0]),np.interp(s,g,t[:,1])]; t/=np.hypot(*t.T)[:,None]; N=np.c_[-t[:,1],t[:,0]]; O=np.zeros((len(s),len(V),3),'f4'); b=int(56/DS)
    for a in range(0,len(s),b):
        p,n=P[a:a+b],N[a:a+b]; cx,cz=(p.min(0)+p.max(0))/2; M=max(np.ptp(p[:,0]),np.ptp(p[:,1]))+38; Z=int(M*KP); ph=np.array(mos.pmos(cx,cz,M,Z)[0]).astype('f4'); X=p[:,None,:]+n[:,None,:]*V[None,:,None]; xy=[((cz+M/2)-X[...,1])*Z/M,(X[...,0]-(cx-M/2))*Z/M]
        for q in range(3): O[a:a+b,:,q]=map_coordinates(ph[...,q],xy,order=1)
    return s,O
def stripes(I,CL=30):   # along x across -> response of a bright stripe 0.1-0.2 m wide
    J=I-np.median(I,1)[:,None]; H=gaussian_filter1d(J,1.4,axis=1); r=8; H=H-np.maximum(np.roll(H,r,1),np.roll(H,-r,1)); H[:,:r]=0; H[:,-r:]=0; return np.clip(H,-20,CL)
W0=len(V)
def prof(H,HS,s):   # per slope: strength over v (in noise units), share of the length that is painted
    o=[]; n=len(s); sm=s-s.mean(); k=int(round(.84*(n-1))); R0=np.arange(n)[:,None]*W0; h=H.ravel(); hs=HS.ravel()
    for b in SL:
        X=(np.arange(W0)[None,:]+np.round(sm*b/DV).astype(int)[:,None]).clip(0,W0-1)+R0; G=np.partition(h[X],k,axis=0)[k]; md=np.median(G); mad=np.median(np.abs(G-md))+.5; o.append(((G-md)/mad,(hs[X]>max(3,md+2*mad)).mean(0)))
    return o
TN=.075; iv=lambda v:int(np.clip(round((v-V[0])/DV),0,len(V)-1)); OFF=np.arange(int(2.75/DV),int(4.45/DV)); WP=-1.1*(((OFF*DV)-3.5)/.45)**2
def sets(PR,n,Lb,Rb,solid_ok,gl=4.5,CM=None):   # best sets of n-1 lines between the edges
    C=[]; k=n-1; g1=Lb-V; g2=V-Rb; p1=np.where(g1<2.55,60*(2.55-g1),0)+np.where(g1>gl,np.minimum(2.2*(g1-gl),8),0); p2=np.where(g2<2.4,60*(2.4-g2),0)+np.where(g2>gl+.5,np.minimum(.25*(g2-gl-.5),1.5),0); nv=len(V); ix=np.arange(nv)[None,:]+OFF[:,None]; bad=ix>=nv; ix=ix.clip(0,nv-1)
    for b,(z0,cv) in enumerate(PR):
        z=np.clip(z0,-1,9)-(0 if solid_ok else 5.)*((cv if CM is None else CM)>.52); B=z-p1; bk=[]
        for j in range(1,k): M=np.where(bad,-1e3,B[ix]+WP[:,None]); a=M.argmax(0); bk.append(a); B=z+M[a,np.arange(nv)]
        e=B-p2
        for _ in range(4):
            m=int(e.argmax()); sc=e[m]
            if sc<-50: break
            L=[m]
            for a in bk[::-1]: L.append(L[-1]+OFF[a[L[-1]]])
            L=L[::-1]; C.append((sc/k,[float(V[x]) for x in L],b,[float(z0[x]) for x in L],[float(cv[x]) for x in L])); e[max(0,m-12):m+13]=-1e4
    C.sort(key=lambda q:-q[0]); o=[]
    for q in C:
        if all(max(abs(x-y) for x,y in zip(q[1],p[1]))>.3 for p in o): o.append(q)
        if len(o)>=7: break
    return o
SF=np.linspace(-.09,.09,13)
def look2(H,s,s0,vs,L):   # second look, 14 m around the place itself: each line to the middle of its own stripe, at most 0.7 m away; a line without paint there moves with its neighbors
    c0=max(0,iv(min(vs))-60); c1=min(W0,iv(max(vs))+61); a,b=max(0.,s0-7),min(L,s0+7); a,b=(0.,min(L,14.)) if a==0 else (max(0.,L-14.),L) if b==L else (a,b); q=(s>=a)&(s<=b); h=H[q][:,c0:c1]; w0=c1-c0; sm=s[q]-s0; n=len(sm)
    if n<20: return vs,[0]*len(vs)
    k=int(round(.84*(n-1))); G=[]; r=int(.7/DV); w=3
    for f in SF: X=(np.arange(w0)[None,:]+np.round(sm*f/DV).astype(int)[:,None]).clip(0,w0-1)+np.arange(n)[:,None]*w0; G.append(np.partition(h.ravel()[X],k,axis=0)[k])
    G=gaussian_filter1d(np.array(G),1.,axis=1); md=np.median(G); mad=np.median(np.abs(G-md))+.5; Z=(G-md)/mad; best=None
    # one slope for all lines of the direction
    for t in range(len(SF)):
        o=[]
        for v in vs:
            m=iv(v)-c0; z=Z[t,m-r:m+r+1]-1.5*(np.arange(-r,r+1)*DV/.7)**2; k2=int(z.argmax()); o.append((float(V[c0+m-r+k2]),float(Z[t,m-r+k2])))
        sc=sum(min(x[1],10) for x in o)-.5*abs(t-6)
        if best is None or sc>best[0]: best=(sc,o)
    o=best[1]; d=[x[0]-v for x,v in zip(o,vs) if x[1]>=4]; 
    if not d: return vs,[0]*len(vs)
    md=float(np.median(d)); return [x[0] if x[1]>=4 and abs(x[0]-v-md)<.45 else v+md for x,v in zip(o,vs)],[int(x[1]>=4) for x in o]
CV=os.environ.get('CURBS','C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/outer_curb_v3.tsv'); SV=collections.defaultdict(list)
if NG:   # the county survey's edges (GROUND's table): outer curb, and the inner one where a median lies between
    I=set(ids)
    for l in open(CV,encoding='utf-8'):
        q=l.split('\t')
        if q[0].isdigit() and int(q[0]) in I and q[4] in('take','read','in') and q[3] and float(q[3])<16: SV[int(q[0]),q[1]].append((float(q[2]),float(q[3])))
def borders(i,s0,T,ok,hard,ow):   # left, right, how known
    le=float(np.interp(s0,T[ok,0],np.abs(T[ok,1]))) if hard else None; ri=-float(np.interp(s0,T[ok,0],np.abs(T[ok,2]))) if hard else None
    if not NG: return (le,ri,'survey') if hard else None
    def sv(d):
        q=min(SV.get((i,d),[]),key=lambda z:abs(z[0]-s0),default=None); return q[1] if q and abs(q[0]-s0)<=9 else None
    R=sv('R'); L=sv('L')
    if R is not None: ri=-R
    if not ow and L is not None: le=L
    if ow and le is not None and (L is None or abs(L-le)>1.): le=None if L is None else L
    elif ow and le is None: le=L
    return le,ri,'survey' if le is not None and ri is not None else 'right' if ri is not None else 'none'
def twin(i,s):   # one-way piece: how far to the left the next piece's map line runs beside it (the other roadway), or None
    p=at(c.P[i],[s])[0]; t=tan(c.P[i],s); n=np.array([-t[1],t[0]]); b=None
    for j in set().union(*(TG.get((int(p[0]//40)+a,int(p[1]//40)+b),()) for a in(-1,0,1) for b in(-1,0,1))):
        if j==i or c.E[j]['link']: continue
        P=c.P[j]; a=P[:-1]; d=P[1:]-a; l=np.hypot(*d.T); l[l<1e-6]=1; u=d/l[:,None]; k=((p-a)*u).sum(1); r=(a+u*k[:,None]-p)@n; ok=(k>=0)&(k<=l)&(np.abs(u@t)>.9)&(r>5)&(r<45)
        if ok.any() and (b is None or r[ok].min()<b): b=float(r[ok].min())
    return b
def lanes_ok(COL,vs,left,right,twoway,PW,first):   # every lane lies on asphalt like its neighbors, lanes 2.5 to 4.8 m; no strong line left over beside the outermost ones
    vs=sorted(vs,reverse=True); g=[a-b for a,b in zip(vs,vs[1:])]
    if any(not 2.5<=x<=4.8 for x in g): return 'gap'
    if twoway is not None and not 2.4<=abs(first-twoway)<=8.5: return 'gap'
    q=lambda a,b:COL[iv(b):iv(a)+1]; ref=np.median(q(vs[0]+1.9,vs[-1]-1.9),0)
    def road(a,b):
        k=q(a,b)-ref; return ((k.mean(1)>28)|((k[:,0]-k[:,2])>18)|((k[:,1]-(k[:,0]+k[:,2])/2)>9)).mean()<.4
    md=[np.median(q(a-.35,a-2.3),0) for a in vs]+[np.median(q(vs[0]+2.3,vs[0]+.35),0)]; rb=[z[0]-z[2] for z in md]   # one lane on grass or dirt colors the middle value too: compare the lanes with each other
    if max(rb)-min(rb)>18: return 'not on asphalt'
    if not all(road(a-.35,a-2.3) for a in vs) or not road(vs[0]+2.3,vs[0]+.35): return 'not on asphalt'
    return ''
def tint(O,H,s,s0,vs):   # color of a line's paint against the asphalt beside it, on its brightest quarter within 14 m: (red - blue) paint minus asphalt, as a share of the paint's own brightness step
    q=np.nonzero(np.abs(s-s0)<=7)[0]; o=[]
    for v in vs:
        k=iv(v); h=H[q][:,max(0,k-6):k+7]; c=h.argmax(1); w=h.max(1); t=np.argsort(-w)[:max(4,len(q)//4)]; X=(max(0,k-6)+c[t]); r=q[t]; pa=O[r,X]; bg=(O[r,np.clip(X-12,0,W0-1)]+O[r,np.clip(X+12,0,W0-1)])/2; d=(pa-bg).mean(0); o.append(float((d[0]-d[2])/max(8.,d.mean())))
    return o
def brighter(H,s,s0,vs):   # brighter paint 0.45 to 1.3 m beside a chosen line: the line is something else (11164: power lines across the road, the dashes stood 0.7 m further left). Paint = the brightest quarter of 14 m, so that one dash is enough
    q=(s>=s0-7)&(s<=s0+7); h=maximum_filter1d(H[q],5,axis=1); n=max(4,h.shape[0]//4); w=np.sort(h,0)[-n:].mean(0); r0,r1=int(.45/DV),int(1.3/DV)
    for v in vs:
        k=iv(v); o=max(w[max(0,k-3):k+4].max(),1.); z=np.r_[w[max(0,k-r1):max(1,k-r0)],w[k+r0:k+r1]]
        if len(z) and z.max()>max(8.,1.5*o): return True
    return False
def left_over(COL,vs,PW,b,side,lim,ref0):   # a strong stripe at lane distance beyond the outermost line, asphalt behind it
    v=max(vs) if side>0 else min(vs); r=[v+side*2.75,v+side*4.4]; a,z=sorted(iv(x) for x in r); 
    if abs(r[0])>16 or z-a<3: return False
    p=max(range(len(SL)),key=lambda t:PW[t][0][a:z+1].max()); k=a+int(PW[p][0][a:z+1].argmax())
    if PW[p][0][k]<4.5: return False
    w=float(V[k]); w=(w+side*.35,w+side*2.3); a,z=sorted(iv(x) for x in w); k=COL[a:z+1]-ref0; return ((k.mean(1)>28)|((k[:,0]-k[:,2])>18)|((k[:,1]-(k[:,0]+k[:,2])/2)>9)).mean()<.4
def yellow(cs,PRO,edge,m,lim):   # best yellow stripe per window as a smooth run
    cand=[]
    for s0,(sm,PW,PY),(le,ri) in zip(cs,PRO,edge):
        q=gaussian_filter1d(np.array([p for p,_ in PY]),3,axis=1); q[:,:iv(ri+3)]=-9; q[:,iv(le-lim):]=-9; C=[]; e=q.max(0); ar=q.argmax(0)
        while len(C)<6 and e.max()>1.2: k=int(e.argmax()); C.append((float(V[k]+SL[ar[k]]*(s0-sm)),float(e[k]),float(PY[ar[k]][1][k]))); e[max(0,k-8):k+9]=-9
        cand.append(C)
    F=[]
    for j,C in enumerate(cand):
        f=[]
        for v,z,_ in C:
            bst=(0.,None)
            for jj in range(max(0,j-3),j):
                for k,(v2,_,_) in enumerate(cand[jj]): bst=max(bst,(F[jj][k][0]-min(12,10*max(0,abs(v-v2)-.35*(j-jj))),(jj,k)),key=lambda q:q[0])
            f.append((min(z,8)+bst[0],bst[1]))
        F.append(f)
    G=[(f[0],j,k) for j,g in enumerate(F) for k,f in enumerate(g)]; run={}
    if G:
        _,j,k=max(G)
        while True:
            run[j]=cand[j][k]; p=F[j][k][1]
            if p is None: break
            j,k=p
    js=sorted(run); return [(float(np.interp(cs[j],[cs[q] for q in js],[run[q][0] for q in js])),run[j][1] if j in run else 0.,np.mean([run[q][2] for q in js]),np.mean([run[q][1] for q in js])) if len(js)>=max(1,.35*m) else None for j in range(m)]
def bend(i,x):   # how far the map line turns within 7 m either side, degrees
    L=c.L[i]; a=np.unwrap([np.arctan2(*tan(c.P[i],min(L,max(0,z)))[::-1]) for z in np.arange(max(0,x-7),min(L,x+7)+.1,2.)]); return np.degrees(a.max()-a.min())
TG=collections.defaultdict(set)
for i,P in enumerate(c.P):
    for a,b in zip(P,P[1:]):
        for t in np.linspace(0,1,2+int(np.hypot(*(b-a))//20)): p=a+(b-a)*t; TG[int(p[0]//40),int(p[1]//40)].add(i)
for i in ids:
    L=c.L[i]; ow=bool(c.E[i]['oneway']); T=pl.get(i,L); ok=~np.isnan(T[:,1])&~np.isnan(T[:,2]); hard=ok.sum()>1; m=max(1,int(round(L/STEP))); cs=(np.arange(m)+.5)*L/m; Q={True:[],False:[]}; NN={True:[],False:[]}; s,O=strip(i,L); H1=stripes(O.mean(2)); H3=stripes(O.mean(2),250); H2=stripes((O[...,0]+O[...,1])/2-O[...,2]); sg=8*.1/DS; S1=gaussian_filter1d(H1,sg,axis=0,truncate=2.5); S2=gaussian_filter1d(H2,sg,axis=0,truncate=2.5); PRO=[]; edge=[]; cache={}; EK=[]; CC=[]; CMX={}; CW=[]
    for s0 in cs:
        a,b=max(0,s0-WN/2),min(L,s0+WN/2)
        if L>WN: a,b=(0,WN) if a==0 else (L-WN,L) if b==L else (a,b)
        u,v=int(a/DS),max(int(a/DS)+2,min(len(s),int(b/DS))); key=(u,v)
        if key not in cache: cache[key]=(float(s[u:v].mean()),prof(H1[u:v],S1[u:v],s[u:v]),prof(H2[u:v],S2[u:v],s[u:v])); CMX[key]=maximum_filter1d(np.max([q[1] for q in cache[key][1]],0),5)   # how solid a stripe is, best over all slants
        PRO.append(cache[key]); CW.append(CMX[key]); u=max(0,int((s0-6)/DS)); CC.append(gaussian_filter1d(np.median(O[u:u+int(12/DS)],0),2,axis=0)); B=borders(i,s0,T,ok,hard,ow)
        if ow and B and B[0] is not None:   # the survey knows outer curbs: left of a median that is the far curb of the other roadway, no border of this one
            tw=twin(i,s0)
            if tw: r=A[i][min(len(A[i])-1,int(s0/L*len(A[i])))][0]; n=sum(r) if r and r!='X' else len(game(i,True,s0)) or 2; B=(None,B[1],'right') if B[0]>tw/2+1.8*n else B
        if B and B[2]=='survey': edge.append(B[:2]); EK.append('survey')
        elif B and B[2]=='right' and B[1] is not None: r=A[i][min(len(A[i])-1,int(s0/L*len(A[i])))][0]; n=sum(r) if r and r!='X' else len(game(i,True,s0)) or 2; edge.append((min(16.,B[1]+3.6*n+3.5),B[1])); EK.append('right')
        else: y=game(i,True,s0)+game(i,False,s0); edge.append((max(y)+4.,min(y)-4.5) if y else (9.,-9.)); EK.append('none')
    soft=ow and any(k!='survey' for k in EK); YL=yellow(cs,PRO,edge,m,3 if not ow else 0) if not ow or soft else None
    if ow and YL and not(YL[0] and YL[0][2]>.45 and YL[0][3]>=4): YL=None   # one way: only a solid yellow edge line counts
    for j,(s0,(sm,PW,PY),(le,ri)) in enumerate(zip(cs,PRO,edge)):
        K['all']+=L/m*(1 if ow else 2); u=s0-sm; r=A[i][min(len(A[i])-1,int(s0/L*len(A[i])))]; yw=YL[j] if YL and (not ow or EK[j]!='survey') else None
        for d in((True,) if ow else(True,False)):
            x=r[0] if d else r[1]; nf='read'
            if x is None and NG: y=game(i,d,s0); x=(0,len(y),0) if y else None; nf='game'
            NN[d].append(nf)
            if x is None or x=='X' or sum(x)<2: Q[d].append(None); K['no line (crossing, one lane)' if x is not None else 'number of lanes not known']+=L/m; continue
            n=sum(x); so=x[0]+x[2]>0 or nf=='game' and False
            if ow: C=sets(PW,n,yw[0]-SL[6]*u+.1 if yw else le,ri,so,4.5 if EK[j]=='survey' or yw else 9.,CW[j])
            else:
                if yw is None: Q[d].append(None); K['two ways, yellow line not found']+=L/m; continue
                if d: C=sets(PW,n,yw[0]+.1,ri,so,4.5,CW[j])
                else: C=[(q[0],[-z for z in q[1]],len(SL)-1-q[2],q[3],q[4]) for q in sets([(PW[len(SL)-1-z][0][::-1],PW[len(SL)-1-z][1][::-1]) for z in range(len(SL))],n,-yw[0]+.1,-le,so,4.5,CW[j][::-1])]
            Q[d].append([(q[0],[v+SL[q[2]]*u for v in q[1]],q[3],q[4],n,x,q[2]) for q in C] or None)
    for d in Q:
        W=Q[d]
        if not W: continue
        F=[]
        for j,C in enumerate(W):   # smooth run of the straight lanes' lines
            if C is None: F.append(None); continue
            pj=j-1 if j and F[j-1] is not None else None; f=[]
            for q in C:
                if pj is None: f.append((q[0]*len(q[1]),-1)); continue
                def tr(p):
                    if p[5][1]==q[5][1]>1: u,w=p[5][0],q[5][0]; t=q[5][1]-1; return sum(min(14,9*max(0,abs(x-y)-.4)) for x,y in zip(p[1][u:u+t],q[1][w:w+t]))
                    a,b=(p[1],q[1]) if len(p[1])<=len(q[1]) else (q[1],p[1]); return sum(min(6,8*max(0,min(abs(x-y) for y in b)-.35)) for x in a)
                f.append(max((F[pj][k][0]+q[0]*len(q[1])-tr(p),k) for k,p in enumerate(W[pj])))
            F.append(f)
        pick=[None]*len(W); j=len(W)-1
        while j>=0:
            if F[j] is None: j-=1; continue
            k=max(range(len(F[j])),key=lambda q:F[j][q][0])
            while True:
                pick[j]=W[j][k]; k=F[j][k][1]
                if k<0: j-=1; break
                j-=1
        th=[None if p is None or p[5][1]<2 else p[1][p[5][0]] for p in pick]; run=[]; cut=set()   # a jump between two windows: the shorter side is not sure
        for j,v in enumerate(th):
            if v is None: continue
            if run and abs(v-th[run[-1][-1]])<=.3+.6*(j-run[-1][-1]): run[-1].append(j)
            else: run.append([j])
        for a,b in zip(run,run[1:]): cut|=set(a if len(a)<=len(b) else b)
        PVs=[None if p is None else look2(H1,s,cs[j],p[1],L)[0] for j,p in enumerate(pick)]
        YQ=[None if q is None else tint(O,H1,s,cs[j],q) for j,q in enumerate(PVs)]
        for j in range(1,len(pick)-1):   # letters or a car's edge pull one place aside: both neighbors agree and this one does not
            a,b,q=PVs[j-1],PVs[j+1],PVs[j]
            if a and b and q and len(a)==len(b)==len(q) and max(abs(x-y) for x,y in zip(a,b))<.35 and max(abs(z-(x+y)/2) for x,y,z in zip(a,b,q))>.45: cut.add(j)
        for j,p in enumerate(pick):
            if p is None: continue
            nb=[pick[q] for q in(j-1,j+1) if 0<=q<len(pick) and pick[q] is not None and len(pick[q][1])==len(p[1])]; st=min(p[2]); stt=float(np.mean(p[2])); near=[max(abs(x-y) for x,y in zip(p[1],q[1])) for q in nb]; ed=EK[j] if EK[j]=='survey' or not(ow and YL and YL[j]) else 'yellow'
            su=int(j not in cut and (st>=3 and stt>=4 or st>=1.5 and stt>=3.5 and bool(near) and min(near)<.35)); 
            if su and (ed in('right','none') or NN[d][j]=='game'): su=int(st>=4 and len(near)>0 and min(near)<.35)
            why=''; PV=PVs[j]
            if PV:
                yy=YL[j][0] if YL and YL[j] and not ow else None; why=lanes_ok(CC[j],PV,edge[j][0],edge[j][1],yy,PRO[j][1],max(PV) if d else min(PV))
                if not why:   # solid is only the line beside a turn lane; any other solid one is the roadway's edge line
                    o=sorted(p[1],reverse=d); tl,tr=p[5][0],p[5][2]; may=set(range(tl))|set(range(len(o)-tr,len(o)))
                    if any(CW[j][iv(v)]>.62 for z,v in enumerate(o) if z not in may): why='solid line'
                if not why and max(np.median([q for q in YQ[max(0,j-2):j+3] if q is not None and len(q)==len(PV)],0))>TN: why='yellow'
                if not why and (NN[d][j]=='game' or ed!='survey' or max(CW[j][iv(v)] for v in p[1])>.62):
                    ref0=np.median(CC[j][iv(min(PV)-1.9):iv(max(PV)+1.9)+1],0)
                    if left_over(CC[j],PV,PRO[j][1],p[6],-1 if d else 1,0,ref0) or ow and left_over(CC[j],PV,PRO[j][1],p[6],1,0,ref0): why='another line beside'
            if not why and su and ow and ed!='none' and min(PV)-edge[j][1]>5.8:   # room for two lanes beside the last line: only where a solid edge line stands at a lane's width
                a,b=iv(min(PV)-4.4),iv(min(PV)-2.75); zz=np.max([q[0] for q in PRO[j][1]],0)[a:b+1]
                if not((zz>=3)&(CW[j][a:b+1]>.62)).any(): why='room for two'
            if not why and su and bend(i,cs[j])>6: why='bend'
            if not why and su and brighter(H3,s,cs[j],PV): why='brighter line beside'
            if not why and su and NN[d][j]=='game': why='number not read'   # 3 of 4 wrong places of the 64 of 22:30 had the game's number (a shoulder and a crosswalk counted as lanes, a third lane missed): only a number somebody has read counts
            if why and su: su=0; K[why]+=L/m
            K['sure' if su else 'not sure']+=L/m; K['sure, number from the game']+=L/m*(su and NN[d][j]=='game');  so=[v for v,cv,z in zip(PV,p[3],p[2]) if cv>.62 and z>=3]; fm=lambda z:' '.join('%+.2f'%v for v in sorted(z,reverse=True)) or '-'
            R.append((i,round(cs[j],1),fm(PV),'%+.2f'%YL[j][0] if YL and YL[j] else '-',fm(so),su,'ab' if d else 'ba',round(st,1),NN[d][j],ed,why))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('edge','s_from_a_m','lines_between_lanes_m','yellow_m','of_these_solid_m','sure','direction','strength_of_weakest','number_from','edges_from','why_not')]+R)
B=K['all']; print('refused: '+' | '.join('%s %.1f %%'%(k,100*K[k]/B) for k in('gap','not on asphalt','another line beside','yellow','solid line','room for two','bend','brighter line beside','number not read'))); print('%s | %.0f m of roadway | sure %.0f %% (of it %.0f %% with the game\'s number of lanes) | not sure %.0f %% | no line to read (crossing, one lane) %.0f %% | yellow line not found %.0f %% | number of lanes not known %.0f %% | %.1f min of one processor, %.1f min by the clock'%(ST[:28],B,100*K['sure']/B,100*K['sure, number from the game']/max(K['sure'],1),100*K['not sure']/B,100*K['no line (crossing, one lane)']/B,100*K['two ways, yellow line not found']/B,100*K['number of lanes not known']/B,(time.process_time()-TT0)/60,(time.time()-T00)/60))
