# prof2plan.py BASE_PLAN CITY OUT_PLAN : the profiles of the lap (lap7.py) as records and rows of the game's lane plan. One street, one smooth line: every number here comes from the profile, nothing is fitted per piece.
#   per piece: the set of all lanes that stand anywhere on it (closed lanes included), S = the middle of that set, left/right = the profile's pavement edges, every 5 m; kind 28 = where a lane of the set is not there, kind 10 = taper lengths, kind 16 = these edges and lanes rule, 31 = lane width
import sys,json,struct,csv; BA,CT,OUT=sys.argv[1:4]
import lap7,numpy as np,roadline as RL,street as St
O,_=lap7.roads(False); c=St.City(CT); l=St.Lanes(BA); R,rest=St.rules(l); cut=json.load(open('tmp/lapcuts.json')); OWN={0,1,2,4,5,6,7,8,9,10,11,12,13,14,15,28,29,30,31}
OW={1:5,2:6,3:7,4:8,5:21}; ROWS={}; LOG=[]; WARN=[]
def across(P,s,M):   # where the line square to the piece at its station s meets the curve M -> metres to the left
    p=St.at(P,[s])[0]; t=np.array(St.tan(P,s)); n=np.array([-t[1],t[0]]); d=M-p; u=d@t; v=d@n; near=np.abs(v)<40; k=np.flatnonzero((u[:-1]<=0)&(u[1:]>0)&near[:-1])
    if not len(k): j=np.abs(np.where(near,u,1e9)).argmin(); return float(v[j]) if abs(u[j])<3 else np.nan
    j=k[np.abs(v[k]).argmin()]; f=-u[j]/(u[j+1]-u[j]); return float(v[j]+f*(v[j+1]-v[j]))
for nm,r in O.items():
    g=r.g; EL=r.xy(r.EL); ER=r.xy(r.ER)
    for (i,a,b),(i2,f) in zip(cut[nm],r.ch):
        assert i==i2 and f and c.E[i]['oneway']; P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); k=L/(b-a)
        on=[z for z in r.slots if min(b,z.c1)-max(a,z.o0)>3. and not(z.c0==z.c1 and z.o0<a and z.c1-a<10 and z.c1<b-3)]   # (a bay that ends a few metres behind the node of its way across ends at the node)
        if not on: WARN.append((i,'no lane')); continue
        p0,p1=min(z.k for z in on),max(z.k for z in on); N=p1-p0+1; 
        if N not in OW: WARN.append((i,'%d lanes'%N)); continue
        mid=r.xy(r.r0-(p0+N/2)*r.w); mk=0
        for p in range(p0,p1+1):
            z=[z for z in on if z.k==p]; kd={x.kind for x in z}
            if kd and 'T' not in kd: mk|=1<<(p-p0)
        rec=l.r[i]; frm=c.E[i]['prof']; to=OW[N]; fl=1|8|16|(4 if r.shR>.9 else 0); l.r[i]=bytes([frm,255 if to==frm else to,fl,N,0,0,mk,0]); m=max(1,int(L//5)); s0=(L-(m-1)*5)/2; kn=np.r_[0,s0+5*np.arange(m),L]
        A=np.array([[across(P,min(max(s,.05),L-.05),M) for M in(EL,ER,mid)] for s in kn])
        for q in range(3):
            ok=np.isfinite(A[:,q]); 
            if not ok.all(): WARN.append((i,'no place at %d of %d knots'%((~ok).sum(),len(ok)))); A[:,q]=np.interp(kn,kn[ok],A[ok,q]) if ok.any() else 0
        l.put(i,L,np.c_[kn,A[:,2]],np.c_[kn,A[:,0]],np.c_[kn,-A[:,1]],step=5.); rw=[(0,0,16,0.,0.)]
        # closed lanes, per side: how many of the outer lanes are not there from where to where. A lane that begins behind another one: the rows overlap over the taper (two closed goes to one closed)
        x=lambda s:round((s-a)*k,2); tO=tC=None; openA=openB=True; J=r.iJ; inJ=lambda u,v:v-u<1.5 or J[int(max(0,u+1)):int(max(u+2,v-1))].all()
        for side,sd in((0,'L'),(1,'R')):
            byk={}; [byk.setdefault(z.k,[]).append(z) for z in on if z.side==sd]; ev=[]; m0=0
            for p,zz in byk.items():
                zz.sort(key=lambda z:z.o0); z=zz[0]
                if z.o1>a+1 and not(z.o0==z.o1 and (z.o1-a<8 or inJ(a,z.o1))): m0+=1; ev.append((z.o0,max(z.o1,z.o0+6.),1))
                for z,z2 in zip(zz,zz[1:]+[None]):
                    if z.c1<b-1 and not(z.c0==z.c1 and z2 is None and (b-z.c1<8 or inJ(z.c1,b))): ev.append((z.c0,max(z.c1,z.c0+6.),-1))
                    elif z.c1>=b-1 and z.c0<b-1 and z.c1>z.c0: ev.append((z.c0,z.c1,-1))
                    if z2 is not None: ev.append((z2.o0,max(z2.o1,z2.o0+6.),1))
            ev.sort(); E=[]
            for t0,t1,d in ev:
                if E and abs(E[-1][0]-t0)<2 and abs(E[-1][1]-t1)<2 and (E[-1][2]>0)==(d>0): E[-1][2]+=d
                else: E.append([t0,t1,d])
            m=m0; st=(-1e9,0.); 
            for t0,t1,d in E+[[1e9,1e9,0]]:
                if m>0:
                    a0=0. if st[0]<-1e8 or st[1]<=a+1 else x(st[0]); a1=L if t1>1e8 or t0>=b-1 else x(t1)
                    if a1-a0>=6: rw.append((m,side,28,a0,a1))
                    else: WARN.append((i,'closed stretch of %.1f m left out'%(a1-a0)))
                    if a0!=0.: q=st[1]-st[0]; tC=q if tC is None else tC; (WARN.append((i,'two closing tapers %.0f %.0f'%(tC,q))) if abs(tC-q)>3 else None)
                    if a1!=L: q=t1-t0; tO=q if tO is None else tO; (WARN.append((i,'two opening tapers %.0f %.0f'%(tO,q))) if abs(tO-q)>3 else None)
                    if a0<=1: openA=False
                    if a1>=L-1: openB=False
                m-=d; st=(t0,t1)
                if m<0: WARN.append((i,'count below none')); m=0
        if openA: rw.append((0,0,28,0.,0.))
        if openB: rw.append((0,0,28,L,L))
        if tO: rw.append((0,0,10,0.,round(tO,1)))
        if tC: rw.append((1,0,10,0.,round(tC,1)))
        if abs(r.w-3.6576)>.02: rw.append((0,0,31,0.,round(r.w,3)))
        ROWS[i]=[(i,)+q for q in rw]; LOG.append((nm,i,round(L,1),N,bin(mk)[2:],' '.join('%d/%d/%d:%.0f-%.0f'%(q[2],q[0],q[1],q[3],q[4]) for q in rw),' '.join(map(str,on))))
gone=[q for q in R if q[0] in ROWS and q[3] in OWN]; rows=[q for q in R if not(q[0] in ROWS and q[3] in OWN)]+[q for i in ROWS for q in ROWS[i]]
l.t=b'TRNS'+struct.pack('<i',len(rows))+b''.join(struct.pack('<iBBBff',*q) for q in rows)+rest; l.write(OUT); z=St.Lanes(OUT); assert len(z.r)==len(l.r)
print(len(ROWS),'pieces from the profile,',len(gone),'old rows gone; of these pieces still rows of other kinds:',sorted({q[3] for q in R if q[0] in ROWS and q[3] not in OWN}))
for q in LOG: print(*q,sep=' | ')
print('WARN',WARN)
