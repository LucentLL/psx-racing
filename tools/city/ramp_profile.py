# ramp_profile.py CITY.bytes SURVEY.gpkg FWYPLACE.bytes LANES.bin OUT.bytes LIST.tsv : every freeway ramp out of ONE smooth line, over its whole length -> Resources/charlotte_rampwidth.bytes ("RMPW" v1, CityMeshes.RampWidth.cs, PSX_CITY_RAMPWIDTH=1)
# (12-30, replaces ramp_width.py, which wrote both edges as the survey has them every 5 m and nothing where the survey's pavement is shared with the freeway: the edges trembled, and before every merge the shoulder shrank from 10 ft to 4 and grew again behind it.)
#   - the middle of the lanes: one smooth line per run of ramp pieces that go on into each other: near the survey's middle, bending as evenly as the map's line and that allow. At a fork or a merge of ramps the lanes on the side away from the branch run straight through.
#   - beside a freeway: the ramp's lanes come to lie along the freeway's outer lane in one easy curve (no corner at the nose).
#   - the shoulders keep one width for the whole ramp (the survey's median, 4 to 12 ft) and change only over 150 ft between two ramps, and to today's 4 ft at a bridge or a street.
# LANES.bin: PSX_LANE_DUMP of a bake with nothing changed on the freeways (outer edges of the lanes per piece). The survey itself never enters the repo or a player.
import os,sys,struct,csv,collections,numpy as np; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import county_pavement as cp; from shapely.geometry import LineString,Point; from shapely.ops import unary_union; from scipy.spatial import cKDTree; import scipy.sparse as sp; from scipy.sparse.linalg import spsolve
CITY,GPKG,PLACE,LANES,OUT,LST=sys.argv[1:7]; F=3.28084; W=3.6576; DS=5.; G=cp.County(GPKG); NODES,_,E,NE=cp.read_map(CITY)
for i,e in enumerate(E): p=np.asarray(e['pts'],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; e.update(i=i,P=p,d=d,L=float(d[-1]))
at=lambda e,s:np.c_[np.interp(s,e['d'],e['P'][:,0]),np.interp(s,e['d'],e['P'][:,1])]
def grid(e): n=max(2,int(round(e['L']/DS))+1); return np.linspace(0,e['L'],n)
def frame(e,s):
    a,b=at(e,np.maximum(0,s-4)),at(e,np.minimum(e['L'],s+4)); t=b-a; t/=np.maximum(np.hypot(*t.T),1e-9)[:,None]; return at(e,s),t,np.c_[-t[:,1],t[:,0]]
RAMP=[e for e in E if e['cls']==5 and e['link'] and e['oneway'] and e['L']>1]; isR={e['i'] for e in RAMP}
DT=np.dtype([('i','<i4'),('s','<f4'),('l','<f4'),('r','<f4')]); a=np.fromfile(LANES,DT); LN={int(q['i'][0]):q for q in np.split(a,np.nonzero(np.diff(a['i']))[0]+1)}
b=open(PLACE,'rb').read(); n,=struct.unpack_from('<i',b,8); o=12; FP={}
for _ in range(n): i,r,c=struct.unpack_from('<iBH',b,o); o+=7; v=np.frombuffer(b,'<f4',2*c,o).reshape(-1,2).astype(float); o+=8*c; FP[i]=v if r==2 else FP.get(i)
FP={k:v for k,v in FP.items() if v is not None}
def med(v,k):
    o=np.full(len(v),np.nan)
    for i in range(len(v)):
        w=v[max(0,i-k):i+k+1]; w=w[np.isfinite(w)]
        if len(w)>=3: o[i]=np.median(w)
    return o
_P=[]; _I=[]
for e in E: v=np.arange(0,e['L']+.01,3.); _P.append(at(e,v)); _I+=[e['i']]*len(v)
_P=np.concatenate(_P); _T=cKDTree(_P)
def shared(i,m,t,n,l,r):
    for j in _T.query_ball_point(m,max(l,r)+2):
        if _I[j]==i: continue
        w=_P[j]-m
        if abs(w@t)<2 and -r+.3<w@n<l-.3 and abs(w@n)>.8: return True
    return False
# --- what the survey says: left and right edge of the ramp's own pavement
SV={}; WH={}; CACHE=os.environ.get('RP_CACHE')
if CACHE and os.path.exists(CACHE): import pickle; SV=pickle.load(open(CACHE,'rb'))
for e in RAMP:
    if e['i'] in SV and len(SV[e['i']][0])==len(grid(e)): continue
    S=grid(e); lf=np.full(len(S),np.nan); rt=lf.copy(); SV[e['i']]=(S,lf,rt)
    if e['bridge'] or e['tunnel'] or len(S)<4: continue
    c,t,n=frame(e,S); g=[x for s,_,x in G.query(c[:,0].min()-22,c[:,1].min()-22,c[:,0].max()+22,c[:,1].max()+22) if s!='Sidewalk']
    if not g: continue
    U=unary_union([x.buffer(.05) for x in g])
    for k,(m,v) in enumerate(zip(c,n)):
        x=LineString([m-v*20,m+v*20]).intersection(U); d=[y for y in getattr(x,'geoms',[x]) if y.geom_type=='LineString' and y.length>1 and y.distance(Point(m))<1.5]
        if not d: continue
        y=max(d,key=lambda y:y.length)
        if y.length<14.5+W*(e['lanes']>2): u=[float(np.dot(np.array(p[:2])-m,v)) for p in (y.coords[0],y.coords[-1])]; lf[k],rt[k]=max(u)-.05,-min(u)-.05
        if np.isfinite(lf[k]) and shared(e['i'],m,t[k],v,lf[k],rt[k]): lf[k]=rt[k]=np.nan
    ML,MR=med(lf,4),med(rt,4); bad=~((np.abs(lf-ML)<.6)&(np.abs(rt-MR)<.6)); lf[bad]=np.nan; rt[bad]=np.nan
if CACHE and not os.path.exists(CACHE): import pickle; pickle.dump(SV,open(CACHE,'wb'))
# --- shoulders: one pair per ramp
SH={}
for e in RAMP:
    S,lf,rt=SV[e['i']]; ok=np.isfinite(lf); nl=e['lanes']*W; typ=(1.16,1.16) if e['lanes']==1 else (1.5,3.1)
    if ok.sum()>=6:
        X=float(np.median(lf[ok]+rt[ok]))-nl; X=min(max(X,2.3),5.4); r=X/2 if e['lanes']==1 else min(3.5,.68*X); SH[e['i']]=(X-r,r); WH[e['i']]='survey'
    else: SH[e['i']]=typ; WH[e['i']]='typical'
# --- which piece goes on into which, and on which side the branch leaves
def ends(n): return [(j,1) for j in NE[n] if E[j]['b']==n and E[j]['oneway'] and E[j]['a']!=E[j]['b']],[(j,0) for j in NE[n] if E[j]['a']==n and E[j]['oneway'] and E[j]['a']!=E[j]['b']]
def direction(j,b,n,r=25.): e=E[j]; r=min(r,e['L']); p=at(e,np.array([e['L']-r if b else r]))[0]-NODES[n]; return p/np.hypot(*p)
NXT={}; PRV={}; OFF={}; BR=[]   # OFF[j,k]: u is the same on both, m_k = m_j + OFF
for n in range(len(NODES)):
    if not any(j in isR for j in NE[n]) or any(not(E[j]['oneway'] and E[j]['cls']>=4) for j in NE[n]): continue
    I,O=ends(n)
    if len(I)+len(O)!=len(NE[n]) or not I or not O: continue
    if len(I)==1 and len(O)==1: j,k=I[0][0],O[0][0]; NXT[j]=k; PRV[k]=j; OFF[j,k]=0. if E[j]['lanes']==E[k]['lanes'] else (E[j]['lanes']-E[k]['lanes'])*W/2; continue   # a lane more or less at a plain joint: on the right
    if len(I)+len(O)!=3: continue
    one,two=(I[0],O) if len(I)==1 else (O[0],I); M=E[one[0]]; dm=-direction(*one,n); ang=[np.degrees(np.arccos(np.clip(direction(*q,n)@dm,-1,1))) for q in two]
    pr=[(E[q[0]]['link'] and not M['link'],a-2.5*E[q[0]]['lanes']) for q,a in zip(two,ang)]; h=min((0,1),key=lambda x:pr[x]); H,B=two[h],two[1-h]; dh,db=direction(*H,n,40.),direction(*B,n,40.); left=dh[0]*db[1]-dh[1]*db[0]>0
    if one[1]==0: left=not left   # seen against the traffic
    j,k=(one[0],H[0]) if one[1]==1 else (H[0],one[0]); NXT[j]=k; PRV[k]=j; D=(E[j]['lanes']-E[k]['lanes'])*W/2; OFF[j,k]=-D if left else D; BR.append((n,B,H,one,left))
def fixed(j):   # the freeway's own place, where one is fixed
    if j in FP: return FP[j]
    return None
# --- runs of ramp pieces
U={}; runs=[]; seen=set()
for e in RAMP:
    i=e['i']
    if i in seen: continue
    while PRV.get(i) in isR and PRV[i] not in seen and PRV[i]!=e['i']: i=PRV[i]
    r=[i]; seen.add(i)
    while NXT.get(r[-1]) in isR and NXT[r[-1]] not in seen: r.append(NXT[r[-1]]); seen.add(r[-1])
    runs.append(r)
BRE={(B[0],B[1]):(n,H,one,left) for n,B,H,one,left in BR}; M={}; told=collections.Counter(); NOSE={}
def host_edge(j,s,side):  # outer edge of the host's lanes from its line, on side +1 left / -1 right (positive outward)
    if j in FP: m=np.interp(s,FP[j][:,0],FP[j][:,1]); return side*m+E[j]['lanes']*W/2
    if j not in LN: return E[j]['lanes']*W/2
    q=LN[j]; return np.interp(s,q['s'],q['l'] if side>0 else q['r'])
def beside(e,b,n,H,left):   # target for the middle of the lanes near a nose: natural gap g between the ramp's inner and the host's outer lane edge -> an easy curve
    S=grid(e); x=e['L']-S if b else S; c,t,nn=frame(e,S); hs,hp=[],[]
    j=H[0]; at_n=n; tot=0
    chain=[]; cur=j
    for _ in range(6):   # the host, away from the node
        h=E[cur]; s=np.arange(0,h['L'],2.5); fa=h['a']==at_n; s=s if fa else h['L']-s; p,th,nh=frame(h,s); side=1 if left else -1
        chain.append((p+nh*side*np.array([host_edge(cur,q,side) for q in s])[:,None],nh*side)); tot+=h['L']; at_n=h['b'] if fa else h['a']; nx=NXT.get(cur) if fa else PRV.get(cur)
        if tot>450 or nx is None: break
        cur=nx
    P=np.concatenate([c_[0] for c_ in chain]); Nh=np.concatenate([c_[1] for c_ in chain]); d,ix=cKDTree(P).query(c); g=((c-P[ix])*Nh[ix]).sum(1)-e['lanes']*W/2   # with m = 0
    sg=np.sign((nn*Nh[ix]).sum(1)); return S,x,g,sg,ix<len(P)-1
rows=[]; cols=[]; vals=[]; rhs=[]; nr=0; nu=0; IDX={}
def eq(c,v,b,w):
    global nr
    for x,y in zip(c,v): rows.append(nr); cols.append(x); vals.append(y*w)
    rhs.append(b*w); nr+=1
for r in runs:
    off=0.; idx=[]; O_=[]; Q=[]; K=[]
    for q,j in enumerate(r):
        e=E[j]; S=grid(e); first=nu if q==0 else nu-1; ix=np.arange(first,first+len(S)); nu=first+len(S); IDX[j]=ix
        if q: off+=OFF[r[q-1],j]
        O_.append(off); e['off']=off; c,t,nn=frame(e,S)
        k0=1 if q else 0; Q.append(c[k0:]); K.append(np.unwrap(np.arctan2(t[:,1],t[:,0]))[k0:])
        S,lf,rt=SV[j]; sl,sr=SH[j]; ok=np.isfinite(lf); X=np.where(ok,lf+rt-e['lanes']*W,0); rr=X/2 if e['lanes']==1 else np.minimum(3.5,.68*X); md=((lf-(X-rr))-(rt-rr))/2
        for k in range(len(S)):
            if ok[k]: eq([ix[k]],[1.],float(np.clip(md[k],-3.,3.))-off,1.)
            else: eq([ix[k]],[1.],-off,.06)
        for b in (0,1):
            n=e['b'] if b else e['a']; z=ix[-1] if b else ix[0]
            if (j,b) in BRE:
                n_,H,one,left=BRE[j,b]; S,x,g,sg,inn=beside(e,b,n,H,left); m=np.array([md[k] if ok[k] else 0. for k in range(len(S))]); g0=g+sg*m; near=x<min(e['L'],420); far=np.flatnonzero(near&(g0>0)&(np.r_[g0[1:],g0[-1]]>-9))
                o_=np.argsort(x); xs,gs=x[o_],g0[o_]; pos=np.flatnonzero(gs>0); 
                if not len(pos): told['nose beyond the piece']+=1; NOSE[j,b]=None; continue
                x0=xs[pos[0]]; sl_=np.clip((np.interp(x0+30,xs,gs)-np.interp(x0-30,xs,gs))/60,.01,.2); cc=min(1.2,max(.5,18*sl_)); de=.25*cc; w=np.where(x<x0+60,1.,np.clip(1-(x-x0-60)/60,0,1)); qn=(g0+np.sqrt(g0**2+cc**2))/2-de; NOSE[j,b]=(x0,sl_)
                for k in range(len(S)):
                    if w[k]>0: eq([ix[k]],[1.],float(np.clip(m[k]+sg[k]*(qn[k]-g0[k]),-9 if x[k]<x0 else -3.5,9 if x[k]<x0 else 3.5))-off,2.5*w[k])
                told['nose']+=1
            elif (NXT.get(j) if b else PRV.get(j)) is None: eq([z],[1.],-off,60.)   # a street or an end: in the middle of the map's line
            else:
                o2=NXT[j] if b else PRV[j]
                if o2 not in isR and fixed(o2) is not None: v=fixed(o2); v=float(v[0,1] if b else v[-1,1]); d=OFF[j,o2] if b else OFF[o2,j]; eq([z],[1.],(v-d if b else v+d)-off,60.); told['goes on into a freeway']+=1
    C=np.concatenate(Q); TH=np.concatenate(K); TH=np.unwrap(TH); ix=np.arange(IDX[r[0]][0],IDX[r[0]][0]+len(C)); h=np.maximum(np.hypot(*np.diff(C,axis=0).T),.5); 
    if len(C)<5: continue
    # bend of the finished line = bend of the map's line + second derivative of the shift; its change per step is kept small
    kap=np.diff(TH)/h; hm=(h[1:]+h[:-1])/2
    def dd(k): a,b_=h[k-1],h[k]; return np.array([2/(a*(a+b_)),-2/(a*b_),2/(b_*(a+b_))])
    for k in range(1,len(C)-2):
        A,B_=dd(k),dd(k+1); v=np.zeros(4); v[1:]+=B_; v[:3]-=A; kk=(kap[min(k+1,len(kap)-1)]+kap[k])/2-(kap[k]+kap[k-1])/2; eq(ix[k-1:k+3],v/h[k],-kk/h[k],float(os.environ.get('BEND','90000')))
    for k in range(1,len(C)-1): eq(ix[k-1:k+2],dd(k),0.,60.)
A=sp.csr_matrix((vals,(rows,cols)),shape=(nr,nu)); Y=np.array(rhs); x=spsolve((A.T@A+1e-9*sp.eye(nu)).tocsc(),A.T@Y)
REC=[]; L=[]; EASE=46.
def plain(j): return E[j]['bridge'] or E[j]['tunnel']
for e in RAMP:
    j=e['i']; S=grid(e); m=x[IDX[j]]+e['off']; a0,b0=SH[j]; sl=np.full(len(S),a0); sr=np.full(len(S),b0); BASE=1.2192
    for b in (0,1):
        o2=NXT.get(j) if b else PRV.get(j); xx=e['L']-S if b else S; br=(j,b) in BRE; street=o2 is None and not br
        if br: continue
        if street or plain(j)!=plain(o2) if o2 is not None else street: tl,tr=BASE,BASE; f=np.clip(1-xx/min(EASE,e['L']),0,1)
        elif o2 in isR: tl,tr=(np.array(SH[j])+np.array(SH[o2]))/2; f=np.clip(1-xx/min(EASE,e['L']),0,1)
        else: continue
        f=f*f*(3-2*f); sl=sl+(tl-sl)*f; sr=sr+(tr-sr)*f
    REC.append((j,2,[(float(p),float(q)) for p,q in zip(S,m)]))
    if not plain(j):
        k=np.ones(len(S),bool)
        for b in (0,1):
            if (NXT.get(j) if b else PRV.get(j)) is None and (j,b) not in BRE: k&=(e['L']-S if b else S)>=25   # toward a street: the crossing's outline or today's width
        if k.sum()>=3:
            h=e['lanes']*W/2; REC.append((j,0,[(float(p),float(q)) for p,q in zip(S[k],(m+h+sl)[k])])); REC.append((j,1,[(float(p),float(q)) for p,q in zip(S[k],(-m+h+sr)[k])]))
    mid=e['P'][len(e['P'])//2]; L.append((j,e['lanes'],round(e['L']*F),WH[j],'%.1f'%(a0*F),'%.1f'%(b0*F),'%.1f'%(m.min()*F),'%.1f'%(m.max()*F),'%.1f'%(100*np.abs(np.diff(m)/np.diff(S)).max()),'bridge' if plain(j) else '',round(mid[0]),round(mid[1])))
b=struct.pack('<Iii',0x524D5057,1,len(REC))
for i,r,v in REC: b+=struct.pack('<iBH',i,r,len(v))+b''.join(struct.pack('<ff',*p) for p in v)
open(OUT,'wb').write(b)
with open(LST,'w',newline='') as f: w=csv.writer(f,delimiter='\t',lineterminator='\n'); w.writerow('ramp lanes length_ft shoulders left_shoulder_ft right_shoulder_ft shift_min_ft shift_max_ft steepest_ft_per_100 kind x z'.split()); w.writerows(L)
sm=np.array([abs(float(q[6])) if abs(float(q[6]))>abs(float(q[7])) else abs(float(q[7])) for q in L]); print(len(RAMP),'ramp pieces in',len(runs),'runs;',dict(told),'; shoulders from the survey on',sum(v=='survey' for v in WH.values()),'; moved aside at most over 6 ft:',int((sm>6).sum()),'; bytes',len(b))
