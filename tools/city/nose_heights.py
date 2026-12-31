# nose_heights.py FILE OUT [LAP.npy REACH_M [rows145.tsv]] : a ramp or slip road beside its street (GROUND 12-30, W.T. Harris at the exit to University City Boulevard).
# Until the two pavements part at the nose they are one sheet of asphalt. Measured on its own line and smoothed, the ramp lay up to 20 in under the street there, and all of it had to fall away across the 10 ft of the gore.
# Here a one-way link that leaves (or joins) a street at less than 30 degrees stays, as long as their pavements touch, within CROSS (2.5 %) of the street's height, counted from the street's line; behind the nose the correction runs out over RUN_M.
# Only section RPRF changes, only for the links named in the report. Run after rprf_splice.mjs and rprf_mix.py.
import os,sys,struct,numpy as np; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import county_pavement as cp
CROSS,RUN_M,GAP=.025,45.,3.5   # GAP: the painted gore between the two pavements before the curb nose
def rprf(b):
    n=struct.unpack_from('<IiI',b,0)[2]; S=[struct.unpack_from('<4sii',b,12+12*i) for i in range(n)]; p0,ln=next((o,l) for t,o,l in S if t==b'RPRF'); p=p0; c,=struct.unpack_from('<I',b,p); p+=4; R={}
    for _ in range(c):
        q=p; e,k,y=struct.unpack_from('<IHh',b,p); p+=8; Y=[y]
        for i in range(k-1):
            d,=struct.unpack_from('<b',b,p); p+=1
            if d==-128: d,=struct.unpack_from('<h',b,p); p+=2
            y+=d; Y.append(y)
        r=b[p]; t=b[p:p+1+4*r]; p+=1+4*r; R[e]=[np.array(Y)/100.,t,b[q:p]]
    assert p-p0==ln; return S,p0,ln,R
def enc(e,Y,t):
    q=np.round(np.asarray(Y)*100).astype(int); o=struct.pack('<IHh',e,len(q),q[0])
    for d in np.diff(q): d=int(d); o+=struct.pack('<b',d) if -128<d<128 else struct.pack('<bh',-128,d)
    return o+t
def main(F,O,LAP=None,REACH=150.,ROWS=None):
    import csv; RW={(int(r['piece']),r['end']):float(r['s']) for r in csv.DictReader(open(ROWS),delimiter='\t')} if ROWS else {}
    b=open(F,'rb').read(); N,_,E,NE=cp.read_map(F); S,p0,ln,R=rprf(b); lap=np.load(LAP)[:,:2] if LAP else None
    G={}
    def geo(e):
        if e not in G: P=np.asarray(E[e]['pts'],float); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; G[e]=(P,s)
        return G[e]
    def street(n,h):   # the street the link leaves: its line on from the node, as one polyline with heights, headed as the link
        m=[e for e in NE[n] if not E[e]['link'] and e in R and len(E[e]['pts'])>1]; out=[]
        for e in m:
            for way in(1,-1):
                if (E[e]['a'] if way>0 else E[e]['b'])!=n: continue
                P,s=geo(e); g=np.linspace(0,s[-1],max(2,int(s[-1]/3)+1)); q=np.c_[np.interp(g,s,P[:,0]),np.interp(g,s,P[:,1])]; y=np.interp(g,np.linspace(0,s[-1],len(R[e][0])),R[e][0])
                if way<0: q,y=q[::-1],y[::-1]
                k=min(len(q)-1,4); d=(q[k]-q[0])/max(1e-6,np.hypot(*(q[k]-q[0]))); out.append((float(d@h),e,q,y,E[e]['width']/2,E[e]['b'] if way>0 else E[e]['a']))
        if not out: return None
        c=max(out,key=lambda o:o[0]); 
        if c[0]<np.cos(np.radians(30)): return None
        q,y,hw,last,at=c[2],c[3],[c[4]]*len(c[2]),c[1],c[5]
        while len(q)*3<220:   # go on along the same street
            d=q[-1]-q[-2]; d=d/np.hypot(*d); nx=None
            for e in NE[at]:
                if e==last or E[e]['link'] or e not in R or len(E[e]['pts'])<2: continue
                P,s=geo(e); g=np.linspace(0,s[-1],max(2,int(s[-1]/3)+1)); r=np.c_[np.interp(g,s,P[:,0]),np.interp(g,s,P[:,1])]; z=np.interp(g,np.linspace(0,s[-1],len(R[e][0])),R[e][0]); far=E[e]['b']
                if E[e]['a']!=at: r,z,far=r[::-1],z[::-1],E[e]['a']
                f=r[1]-r[0]; f=f/max(1e-6,np.hypot(*f)); v=float(f@d)
                if v>.8 and (nx is None or v>nx[0]): nx=(v,e,r,z,far)
            if nx is None: break
            q=np.r_[q,nx[2][1:]]; y=np.r_[y,nx[3][1:]]; hw+= [E[nx[1]]['width']/2]*(len(nx[2])-1); last,at=nx[1],nx[4]
        return q,y,np.array(hw)
    ch={}; rep=[]; off={}
    line=lambda e,way:(lambda P,s:(lambda g:(np.c_[np.interp(g,s,P[:,0]),np.interp(g,s,P[:,1])][::way],g))(np.linspace(0,s[-1],max(2,int(s[-1]/2)+1))))(*geo(e))
    ok=lambda e:E[e]['link'] and E[e]['oneway'] and e in R and len(E[e]['pts'])>1 and geo(e)[1][-1]>1
    roots=sorted({n for e in range(len(E)) if ok(e) for n in(E[e]['a'],E[e]['b']) if any(not E[k]['link'] and k in R for k in NE[n])})
    for n in roots:
        if lap is not None and np.hypot(*(lap-N[n]).T).min()>REACH: continue
        for way in(1,-1):                                                    # 1: links that leave the street here, -1: links that join it here
            for e0 in [e for e in NE[n] if ok(e) and (E[e]['a'] if way>0 else E[e]['b'])==n]:
                C=[e0]; at=E[e0]['b' if way>0 else 'a']; Q,_=line(e0,way); own=[np.full(len(Q),0)]; ln_=geo(e0)[1][-1]
                while ln_<260 and not any(not E[k]['link'] for k in NE[at]):   # the ramp may be several links: go on along the straightest
                    d=Q[-1]-Q[-2]; d=d/max(1e-6,np.hypot(*d)); nx=None
                    for k in NE[at]:
                        if k in C or not ok(k) or (E[k]['a'] if way>0 else E[k]['b'])!=at: continue
                        r,_=line(k,way); f=r[1]-r[0]; v=float(f@d/max(1e-6,np.hypot(*f)))
                        if v>.5 and (nx is None or v>nx[0]): nx=(v,k,r)
                    if nx is None: break
                    C.append(nx[1]); Q=np.r_[Q,nx[2]]; own.append(np.full(len(nx[2]),len(C)-1)); ln_+=geo(nx[1])[1][-1]; at=E[nx[1]]['b' if way>0 else 'a']
                own=np.concatenate(own); U=np.r_[0,np.cumsum(np.hypot(*np.diff(Q,axis=0).T))]; k=min(len(Q)-1,max(1,int(np.searchsorted(U,12)))); h=(Q[k]-Q[0])/max(1e-6,np.hypot(*(Q[k]-Q[0]))); st=street(n,h)
                if st is None or U[-1]<15: continue
                mq,my,mh=st; A=mq[:-1]; D=np.diff(mq,axis=0); l=np.maximum(np.hypot(*D.T),1e-6); V=Q[:,None]-A[None]; f=np.clip((V*D[None]).sum(2)/l**2,0,1); w=np.hypot(*(V-D[None]*f[...,None]).transpose(2,0,1)); j=w.argmin(1); i=np.arange(len(Q)); lat=w[i,j]; ym=my[j]+(my[j+1]-my[j])*f[i,j]; hm=mh[j]; hl=np.array([E[C[o]]['width']/2 for o in own])
                by=lat<hm+hl+GAP; m=len(by) if by.all() else int(np.argmin(by))
                r0=0.
                for c0_ in C:                          # the surveyed outline's row on the ramp says where the curb nose is
                    k_=(c0_,'a' if way>0 else 'b'); lk=geo(c0_)[1][-1]
                    if k_ in RW: ro=RW[k_] if way>0 else lk-RW[k_]; m=max(m,min(len(by)-1,int(np.searchsorted(U,r0+ro)))) if lat[min(len(by)-1,int(np.searchsorted(U,r0+ro)))]<25 else m; break
                    r0+=lk
                if m<3 or m>=len(by): continue        # never parts from it: a bay, not a ramp
                if os.environ.get('TELL')==str(e0): print(C,'nose',U[m-1],'lat',lat[:m:3].round(1),'half',hm[m-1],hl[m-1],'street',ym[:m:3].round(2))
                yl=np.concatenate([np.interp(np.linspace(0,1,int((own==o).sum())),np.linspace(0,1,len(R[c][0])),(ch.get(c,R[c][0]))[::way]) for o,c in enumerate(C)]); d=yl-ym
                if os.environ.get('TELL')==str(e0): print('ramp',yl[:m+3:3].round(2),'less street',(d/.0254)[:m+3:3].round(1))
                if abs(d[m-1])>1.: continue           # a wall between them already: not one pavement
                c=np.clip(d,-CROSS*lat,CROSS*lat)-d; c[m:]=0; c0=c[m-1]; run=min(RUN_M,.8*(U[-1]-U[m-1])); z=np.clip((U[m-1:]-U[m-1])/max(run,1e-6),0,1); c[m-1:]=c0*(1-z*z*(3-2*z)); g=np.arange(0,U[-1]+1,1.); c1=np.interp(g,U,c); c1=np.convolve(np.pad(c1,5,mode='edge'),np.ones(11)/11,'valid'); c1*=np.clip(g/8,0,1); c=np.interp(U,g,c1)
                if np.abs(c).max()<.04: continue
                gr=lambda y:np.abs(np.diff(y)/np.maximum(np.diff(U),.5)).max()*100; rep.append((abs(c0),'+'.join(map(str,C)),'leaves' if way>0 else 'joins',U[m-1],d[m-1]/.0254,(d[m-1]+c0)/.0254,gr(yl),gr(yl+c),*Q[m-1]))
                for o,e in enumerate(C):
                    v=c[own==o]; Y=ch.get(e,R[e][0]); ch[e]=Y+np.interp(np.linspace(0,1,len(Y)),np.linspace(0,1,len(v)),v)[::way]
                    if o: off[E[e]['a' if way>0 else 'b']]=v[0]
    for n,o in off.items():                                                  # another link at a joint of the ramp comes along
        for e in NE[n]:
            if e in ch or e not in R or abs(o)<.005: continue
            Y=R[e][0]; L=geo(e)[1][-1]; g=np.linspace(0,L,len(Y)); g=g if E[e]['a']==n else L-g; z=np.clip(g/max(1.,min(RUN_M,.8*L)),0,1); ch[e]=Y+o*(1-z*z*(3-2*z)); rep.append((0,str(e),'comes along',0,o/.0254,o/.0254,0,0,*N[n]))
    new=b''.join(enc(e,ch[e],R[e][1]) if e in ch else R[e][2] for e in R); sec=b[p0:p0+4]+new; shift=len(sec)-ln; hdr=bytearray(b[:12])
    for tg,o,l in S: hdr+=struct.pack('<4sii',tg,o+(shift if o>p0 else 0),l+(shift if tg==b'RPRF' else 0))
    out=bytes(hdr)+b[len(hdr):p0]+sec+b[p0+ln:]; open(O,'wb').write(out); S2,_,_,R2=rprf(out); assert all(np.array_equal(R2[e][0],R[e][0]) for e in R if e not in ch)
    print(len(ch),'links corrected'); [print('  %s %s, nose at %3.0f m (%.0f,%.0f): %+.0f in beside the street, now %+.0f; steepest %.1f -> %.1f %%'%(r[1],r[2],r[3],r[8],r[9],r[4],r[5],r[6],r[7])) for r in sorted(rep,reverse=True)]
if __name__=='__main__': a=sys.argv; main(a[1],a[2],a[3] if len(a)>3 else None,float(a[4]) if len(a)>4 else 150.,a[5] if len(a)>5 else None)
