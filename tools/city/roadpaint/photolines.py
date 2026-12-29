# photolines.py PLAN_FOR_EDGES "STREET"|piece,piece OUT.tsv [step m] : place of the painted lines read from the photo itself, every 12 m (window 28 m). The lane positions of the plan are NOT used; from outside come only the number of lanes (reading of rd10, two readers) and the pavement's edges.
# White: bright narrow stripes along the road, each window tried with small slopes; the n-1 lines of a direction are the set with the best stripes at lane distance (2.8 to 4.4 m), a smooth run along the piece decides between sets. Yellow: the same on (R+G)/2-B.
import sys,os,pickle; PL,ST,OUT=sys.argv[1:4]; CA=os.environ.get('PLCACHE','D:/Claude Code/scratch_1224/lanes/tmp/plc/'); os.makedirs(CA,exist_ok=True); STEP=float(sys.argv[4]) if len(sys.argv)>4 else 12.; sys.argv=['x']; import streetnum as S,mos,numpy as np,collections,csv
from street import at,tan,Lanes
from scipy.ndimage import map_coordinates,gaussian_filter1d
c=S.city(); ids=[int(z) for z in ST.split(',')] if ST[0].isdigit() else [e['i'] for e in c.E if e['name']==ST and not e['link']]; A=S.mine(c,ids); pl=Lanes(PL)
DV=.05; V=np.arange(-17,17.001,DV); KP=12.; WN=28.; SL=np.linspace(-.045,.045,13); R=[]; K=collections.Counter()
def stripes(I):   # along x across -> response of a bright stripe 0.1-0.2 m wide
    J=I-np.median(I,1)[:,None]; H=gaussian_filter1d(J,1.4,axis=1); r=8; H=H-np.maximum(np.roll(H,r,1),np.roll(H,-r,1)); H[:,:r]=0; H[:,-r:]=0; return np.clip(H,-20,30)
def prof(H,s):   # per slope: strength over v (in noise units), share of the length that is painted
    o=[]; n=len(s); sm=(s-s.mean())
    for b in SL:
        sh=np.round(sm*b/DV).astype(int); X=(np.arange(H.shape[1])[None,:]+sh[:,None]).clip(0,H.shape[1]-1); G=np.take_along_axis(H,X,1); q=np.percentile(G,84,axis=0); md=np.median(q); mad=np.median(np.abs(q-md))+.5; o.append(((q-md)/mad,(gaussian_filter1d(G,8,axis=0)>max(3,md+2*mad)).mean(0)))
    return o
iv=lambda v:int(np.clip(round((v-V[0])/DV),0,len(V)-1))
def sets(PR,n,Lb,Rb,solid_ok):   # best sets of n-1 lines between the edges; candidates (score, lines, slope index)
    C=[]; k=n-1; off=np.arange(int(2.75/DV),int(4.45/DV)); wp=-1.1*(((off*DV)-3.5)/.45)**2
    for b,(z,cv) in enumerate(PR):
        z=np.clip(z,-1,9)-(5. if not solid_ok else 0)*(cv>.52); B=[]; g=Lb-V; f=z-np.where(g<2.55,60*(2.55-g),0)-np.where(g>4.5,np.minimum(2.2*(g-4.5),8),0); B=[f]; bk=[]
        for j in range(1,k):
            M=np.full((len(off),len(V)),-1e3)
            for a,(o,w) in enumerate(zip(off,wp)): M[a,:len(V)-o]=B[-1][o:]+w
            a=M.argmax(0); bk.append(a); B.append(z+M[a,np.arange(len(V))])
        g=V-Rb; e=B[-1]-np.where(g<2.4,60*(2.4-g),0)-np.where(g>5,np.minimum(.25*(g-5),1.5),0)
        for _ in range(4):
            m=int(e.argmax()); sc=e[m]
            if sc<-50: break
            L=[m]
            for a in bk[::-1]: L.append(L[-1]+off[a[L[-1]]])
            C.append((sc/k,[float(V[x]) for x in L[::-1]],b,[float(PR[b][0][x]) for x in L[::-1]],[float(PR[b][1][x]) for x in L[::-1]])); e[max(0,m-12):m+13]=-1e4
    C.sort(key=lambda q:-q[0]); o=[]
    for q in C:
        if all(max(abs(x-y) for x,y in zip(q[1],p[1]))>.3 for p in o): o.append(q)
        if len(o)>=7: break
    return o
for i in ids:
    L=c.L[i]; ow=c.E[i]['oneway']; T=pl.get(i,L); ok=~np.isnan(T[:,1])&~np.isnan(T[:,2]); m=max(1,int(round(L/STEP))); cs=(np.arange(m)+.5)*L/m; Q={True:[],False:[]}; ye=[]
    fc=CA+'%d_%g.pkl'%(i,STEP); PRO=pickle.load(open(fc,'rb')) if os.path.exists(fc) else None; new=[]
    for s0 in cs if PRO is None else []:
        a,b=max(0,s0-WN/2),min(L,s0+WN/2)
        if L>WN: a,b=(0,WN) if a==0 else (L-WN,L) if b==L else (a,b)
        s=np.arange(a+.05,b,.1); P=np.array(at(c.P[i],s)); g=np.arange(a,b+1,2.); t=np.array([tan(c.P[i],min(z,L)) for z in g]); t=np.c_[np.interp(s,g,t[:,0]),np.interp(s,g,t[:,1])]; t/=np.hypot(*t.T)[:,None]; N=np.c_[-t[:,1],t[:,0]]
        cx,cz=(P.min(0)+P.max(0))/2; M=max(np.ptp(P[:,0]),np.ptp(P[:,1]))+38; Z=int(M*KP); ph=np.array(mos.pmos(cx,cz,M,Z)[0]).astype(float); X=P[:,None,:]+N[:,None,:]*V[None,:,None]; xy=[((cz+M/2)-X[...,1])*Z/M,(X[...,0]-(cx-M/2))*Z/M]
        rgb=[map_coordinates(ph[...,q],xy,order=1) for q in range(3)]; PW=prof(stripes(sum(rgb)/3),s); PY=prof(stripes((rgb[0]+rgb[1])/2-rgb[2]),s)
        new.append((float(s.mean()),[(p.astype('f2'),q.astype('f2')) for p,q in PW],[(p.astype('f2'),q.astype('f2')) for p,q in PY]))
    if PRO is None: PRO=new; pickle.dump(PRO,open(fc,'wb'))
    if os.environ.get('PLONLY'): continue
    # yellow first: the best stripe per window, then a smooth run along the piece (two lines of a double yellow count as one)
    YL=[]
    if not ow:
        cand=[]
        for s0,(sm,PW,PY) in zip(cs,PRO):
            le,ri=(np.interp(s0,T[ok,0],np.abs(T[ok,1])),-np.interp(s0,T[ok,0],np.abs(T[ok,2]))) if ok.sum()>1 else (9.,-9.); q=np.array([gaussian_filter1d(p.astype(float),3) for p,_ in PY]); q[:,:iv(ri+3)]=-9; q[:,iv(le-3):]=-9; C=[]; e=q.max(0); ar=q.argmax(0)
            while len(C)<6 and e.max()>1.2: k=int(e.argmax()); C.append((float(V[k]+SL[ar[k]]*(s0-sm)),float(e[k]))); e[max(0,k-8):k+9]=-9
            cand.append(C)
        F=[]
        for j,C in enumerate(cand):
            f=[]
            for v,z in C:
                bst=(0.,None)
                for jj in range(max(0,j-3),j):
                    for k,(v2,_) in enumerate(cand[jj]):
                        t=F[jj][k][0]-min(12,10*max(0,abs(v-v2)-.35*(j-jj))); bst=max(bst,(t,(jj,k)),key=lambda q:q[0])
                f.append((min(z,8)+bst[0],bst[1]))
            F.append(f)
        G=[(f[0],j,k) for j,g in enumerate(F) for k,f in enumerate(g)]; run={}
        if G:
            _,j,k=max(G)
            while True:
                run[j]=cand[j][k]; p=F[j][k][1]
                if p is None: break
                j,k=p
        js=sorted(run); YL=[(float(np.interp(cs[j],[cs[q] for q in js],[run[q][0] for q in js])),run[j][1] if j in run else 0.) if len(js)>=max(1,.35*m) else None for j in range(m)]
    for s0,(sm,PW,PY) in zip(cs,PRO):
        K['all']+=L/m*(1 if ow else 2); PW=[(p.astype(float),q.astype(float)) for p,q in PW]; PY=[(p.astype(float),q.astype(float)) for p,q in PY]
        le,ri=(np.interp(s0,T[ok,0],np.abs(T[ok,1])),-np.interp(s0,T[ok,0],np.abs(T[ok,2]))) if ok.sum()>1 else (9.,-9.); u=s0-sm
        yb=max(range(len(SL)),key=lambda q:PY[q][0][iv(ri):iv(le)].max()); zy=PY[yb][0].copy(); zy[:iv(ri+.2)]=-9; zy[iv(le-.2):]=-9; Y=[]
        while len(Y)<3 and zy.max()>5: q=int(zy.argmax()); Y.append((float(V[q]+SL[yb]*u),float(zy[q]))); zy[max(0,q-4):q+5]=-9
        ye.append(sorted(Y,reverse=True)); r=A[i][min(len(A[i])-1,int(s0/L*len(A[i])))]
        yw=None if ow else YL[len(ye)-1] if YL else None
        for d in((True,) if ow else(True,False)):
            x=r[0] if d else r[1]
            if x is None or x=='X' or sum(x)<2: Q[d].append(None); K['no line (crossing, one lane)']+=L/m; continue
            n=sum(x); so=x[0]+x[2]>0
            if ow: C=sets(PW,n,le,ri,so)
            else:   # the direction's inner border: yellow line if seen, else the middle left open
                if yw is None: Q[d].append(None); K['two ways, yellow line not found']+=L/m; continue
                y=[yw[0]-SL[len(SL)//2]*u]
                if d: C=sets(PW,n,y[0]+.1,ri,so)
                else: C=[(q[0],[-z for z in q[1]],len(SL)-1-q[2],q[3],q[4]) for q in sets([(PW[len(SL)-1-j][0][::-1],PW[len(SL)-1-j][1][::-1]) for j in range(len(SL))],n,-y[0]+.1,-le,so)]
            Q[d].append([(q[0],[v+SL[q[2]]*u for v in q[1]],q[3],q[4],n,x) for q in C] or None)
    for d in Q:
        W=Q[d]
        if not W: continue
        # smooth run: the lines of neighboring windows lie within 0.5 m of each other
        F=[]; 
        for j,C in enumerate(W):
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
        # a jump of the straight lanes' lines between two windows: the shorter side is not sure
        th=[None if p is None or p[5][1]<2 else p[1][p[5][0]] for p in pick]; run=[]; cut=set()
        for j,v in enumerate(th):
            if v is None: continue
            if run and abs(v-th[run[-1][-1]])<=.3+.6*(j-run[-1][-1]): run[-1].append(j)
            else: run.append([j])
        for a,b in zip(run,run[1:]): cut|=set(a if len(a)<=len(b) else b)
        for j,p in enumerate(pick):
            if p is None: continue
            nb=[pick[q] for q in(j-1,j+1) if 0<=q<len(pick) and pick[q] is not None and len(pick[q][1])==len(p[1])]; st=min(p[2]); stt=float(np.mean(p[2])); near=[max(abs(x-y) for x,y in zip(p[1],q[1])) for q in nb]; su=int(ok.sum()>1 and j not in cut and (st>=3 and stt>=4 or st>=1.5 and stt>=3.5 and bool(near) and min(near)<.35))
            K['sure' if su else 'not sure']+=L/m; so=[v for v,cv,z in zip(p[1],p[3],p[2]) if cv>.62 and z>=3]
            R.append((i,round(cs[j],1),'ab' if d else 'ba',' '.join('%+.2f'%v for v in p[1]),(' '.join('%+.2f'%v for v,_ in ye[j]) or '-') if ow else ('%+.2f'%YL[j][0] if YL[j] else '-'),' '.join('%+.2f'%v for v in so) or '-',su,round(st,1),round(stt,1)))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('edge','s_from_a_m','direction','lines_between_lanes_m','yellow_m','of_these_solid_m','sure','weakest','mean')]+R)
B=K['all']-K['no line (crossing, one lane)']; print('%s: (two ways without a yellow line found: %.0f m left out) lines read on %.0f of %.0f m of roadway: sure %.0f m (%.0f %%), not sure %.0f m; no line to read (crossing, one lane) %.0f m'%(ST[:40],K['two ways, yellow line not found'],K['sure']+K['not sure'],B,K['sure'],100*K['sure']/max(B,1),K['not sure'],K['no line (crossing, one lane)']))
