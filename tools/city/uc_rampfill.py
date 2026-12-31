# uc/rampfill.py DATA OUT.bytes REPORT.tsv [LIST] : the ramp width file never falls silent on a ramp. (12-30: where it was silent, at the last 80 ft before a crossing or a joint, the game faded the
# ramp back to its old width over up to 400 ft: every ramp pinched 5 to 12 ft before its crossing.) Silent stretches, side by side: the survey where no other road shares that side's pavement, else a straight line between the known
# values, beyond the last one its value held; toward a bridge or a ramp piece without a record the width eases to today's, 1 in 20. LIST: only ramps in these tiles change.
import sys,struct,numpy as np; sys.path[:0]=['uc','.',r"D:\Claude Code\scratch_1224\ground\pysite",r'D:\Claude Code\wt\ground\tools\city']
import shapely,streetfile as F,county_pavement as cp; from shapely.ops import unary_union; from scipy.spatial import cKDTree
D,O,RP=sys.argv[1:4]; LI={tuple(map(int,l.split(','))) for l in open(sys.argv[4]) if ',' in l} if len(sys.argv)>4 else None; import os; DB=[int(x) for x in os.environ.get('DBG','').split(',') if x]
G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); MAP=D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'; E=[]
for i,e in enumerate(cp.read_map(MAP)[2]): p=np.asarray(e['pts'],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; E.append(dict(i=i,p=p,d=d,L=float(d[-1]),**{k:e[k] for k in ('a','b','cls','link','bridge','lanes','width')}))
b=open(D+'/Assets/PSXRacing/Resources/charlotte_rampwidth.bytes','rb').read(); n=struct.unpack_from('<Iii',b,0)[2]; at=12; W={}
for _ in range(n): e,w,c=struct.unpack_from('<iBH',b,at); at+=7; W.setdefault((e,w),[]).append(np.frombuffer(b,'<f4',2*c,at).reshape(-1,2).astype(float)); at+=8*c
g=lambda q,s:np.c_[np.interp(s,q['d'],q['p'][:,0]),np.interp(s,q['d'],q['p'][:,1])]
Pt=[]; I=[]
for q in E: v=np.arange(0,q['L']+.01,3.); Pt.append(g(q,v)); I+=[q['i']]*len(v)
Pt=np.concatenate(Pt); I=np.array(I); T=cKDTree(Pt); node={}
for q in E: node.setdefault(q['a'],[]).append(q['i']); node.setdefault(q['b'],[]).append(q['i'])
U=np.arange(0,16,.1); mv=lambda z,k:np.array([z[max(0,j-min(j,len(z)-1-j,k)):j+min(j,len(z)-1-j,k)+1].mean() for j in range(len(z))])
P={e for e,w in W if w<2}; HAD=set(P); NEW={}; rep=[]; NOREC=set()
FP=D+'/Assets/PSXRacing/Resources/charlotte_fwyplace.bytes'   # the lanes' middle of a piece the ramp file does not name
import os
if os.path.exists(FP):
    b2=open(FP,'rb').read(); n2=struct.unpack_from('<Iii',b2,0)[2]; a2=12; MID={}
    for _ in range(n2): e,w,c=struct.unpack_from('<iBH',b2,a2); a2+=7; MID.setdefault((e,w),[]).append(np.frombuffer(b2,'<f4',2*c,a2).reshape(-1,2).astype(float)); a2+=8*c
else: MID={}
SKIP={int(l.split('\t')[2]) for l in open(os.environ['PROFS']).read().splitlines()[1:]} if os.environ.get('PROFS') else set()   # pieces whose edges come from LANES' profile keep what they have
P|={q['i'] for q in E if q['cls']==5 and q['link'] and not q['bridge'] and q['L']>=20}   # (15:20) every ramp piece on the ground, also those the first program left at today's width
P-=SKIP; HAD-=SKIP
for e in [*sorted(P-HAD),*sorted(HAD)]:
    q=E[e]; L=q['L']; S=np.arange(0,L,5.); S=np.r_[S[S<L-1],L]; m=g(q,S); t=g(q,np.minimum(S+1,L))-g(q,np.maximum(S-1,0)); t/=np.hypot(*t.T)[:,None]; nl=np.c_[-t[:,1],t[:,0]]
    if LI is not None and not any(tuple(x) in LI for x in np.floor(m/256).astype(int)): continue
    sv=unary_union([x for y,_,x in G.query(*(m.min(0)-22),*(m.max(0)+22)) if y!='Sidewalk']).buffer(.05); shapely.prepare(sv); M2=W.get((e,2)) or MID.get((e,2)); mid=np.interp(S,*M2[0].T) if M2 else np.zeros(len(S)); half=q['lanes']*3.66/2
    for sd,sg in ((0,1),(1,-1)):
        known=np.full(len(S),np.nan)
        for x in W.get((e,sd),[]): k=(S>=x[0,0]-.01)&(S<=x[-1,0]+.01); known[k]=np.interp(S[k],x[:,0],x[:,1])
        sur=np.full(len(S),np.nan)
        beside=np.zeros(len(S),bool)       # (12-30, 15:45) at a gore the inner side is shared: there the ramp keeps today's 4 ft beyond its lanes, else the painted V breaks (six did on I-485 West)
        for j in np.where(np.isnan(known))[0]:
            for x in {int(I[c]) for c in T.query_ball_point(m[j],half+1.2+16)}-{e}:
                w=np.linspace(0,E[x]['L'],int(E[x]['L']/2)+2); s0=w[int(np.argmin(np.hypot(*(g(E[x],w)-m[j]).T)))]; y=g(E[x],np.array([s0]))[0]-m[j]
                tx=g(E[x],np.array([min(s0+1,E[x]['L'])]))[0]-g(E[x],np.array([max(s0-1,0)]))[0]; tx/=np.hypot(*tx); v=sg*(y@nl[j])
                if abs(tx@t[j])>.9 and abs(y@t[j])<3 and v>.3 and v-(E[x]['width'] or E[x]['lanes']*3.66)/2-half-1.2-sg*mid[j]<1.5: beside[j]=True
        sur[beside]=half+1.2+sg*mid[beside]
        for j in np.where(np.isnan(known)&~beside)[0]:
            h=~shapely.contains_xy(sv,m[j]+nl[j]*(mid[j]+sg*U[:,None])); z=np.where(h)[0]; r=(U[z[0]] if len(z) else 99)+sg*mid[j]
            if r-sg*mid[j]<half-1. or r-sg*mid[j]>half+6.5:
                if e in DB: print(e,'LR'[sd],round(S[j]),'range r %.1f mid %.1f half %.1f'%(r,sg*mid[j],half))
                continue        # narrower than its lanes, or more than 21 ft of shoulder: a gore, a crossing or a hole in the survey
            c=np.array([x for x in T.query_ball_point(m[j],r+3) if I[x]!=e],int)
            if len(c):
                w=Pt[c]-m[j]; v=sg*(w@nl[j]); 
                if ((np.abs(w@t[j])<2)&(v>.5)&(v<r+1.5)).any():
                    if e in DB: print(e,'LR'[sd],round(S[j]),'road',sorted({int(x) for x in I[c][(np.abs(w@t[j])<2)&(v>.5)&(v<r+1.5)]}),'r %.1f'%r)
                    continue    # another road lies in this side's pavement
            sur[j]=r
            if e in DB: print(e,'LR'[sd],round(S[j]),'ok %.1f mid %.1f'%(r,sg*mid[j]))
        z=np.where(np.isnan(known),sur,known); ok=np.isfinite(z)
        if not ok.any(): NEW[e,sd]=[x for x in W.get((e,sd),[])]; continue
        # a surveyed value that jumps from the last known one by more than 1 in 6 is no edge of this ramp
        for order in (range(len(S)),range(len(S)-1,-1,-1)):
            last=None
            for j in order:
                if not np.isfinite(z[j]): continue
                if np.isnan(known[j]) and last is not None and abs(z[j]-z[last])>.35+abs(S[j]-S[last])/6: z[j]=np.nan; continue
                last=j
        ok=np.isfinite(z)
        if e not in HAD and ok.mean()<.4: NOREC.add(e); continue      # nearly nothing to be read: this piece keeps today's width
        f=np.interp(S,S[ok],z[ok]); sm=mv(f,3); f=np.where(np.isfinite(known),f,sm)
        for end,j0,nd in ((0.,0,q['a']),(L,len(S)-1,q['b'])):       # what goes on behind this end?
            o=[k for k in node[nd] if k!=e]
            if len(o)==1 and E[o[0]]['link'] and E[o[0]]['L']>=20 and (E[o[0]]['bridge'] or o[0] not in P or o[0] in NOREC):
                today=half+1.2+ (sg*mid[j0]); c=np.abs(S-end)/20.; f=np.where(f>today+c,np.maximum(today+c,today),f)
        NEW[e,sd]=[np.c_[S,f]]; ad=np.isnan(known); rep.append((e,'LR'[sd],L,int(ad.sum()*5),int((ad&np.isfinite(sur)).sum()*5)))
# two ramps that meet end to end share one value there
for nd,v in node.items():
    if len(v)!=2 or any(k not in P for k in v): continue
    a,c=v; ea,ec=E[a]['b']==nd,E[c]['b']==nd
    for sd in (0,1):
        s2=sd if ea!=ec else 1-sd
        if (a,sd) not in NEW or (c,s2) not in NEW or len(NEW[a,sd])!=1 or len(NEW[c,s2])!=1: continue
        x,y=NEW[a,sd][0],NEW[c,s2][0]; ma=(1 if sd==0 else -1); xa,yc=x[-1 if ea else 0,1],y[-1 if ec else 0,1]; mm=(xa+yc)/2
        for z,en,val in ((x,ea,xa),(y,ec,yc)): dd=np.abs(z[:,0]-(z[-1,0] if en else z[0,0])); z[:,1]+=(mm-val)*np.clip(1-dd/30,0,1)
for k,v in NEW.items(): W[k]=v
REC=[(e,w,x) for (e,w),l in W.items() for x in l if len(x)>1]
open(O,'wb').write(struct.pack('<Iii',0x524d5057,1,len(REC))+b''.join(struct.pack('<iBH',e,w,len(x))+x.astype('<f4').tobytes() for e,w,x in REC))
open(RP,'w').write('ramp\tside\tlength_m\tfilled_m\tof_it_from_survey_m\n'+''.join('%d\t%s\t%.0f\t%d\t%d\n'%r for r in rep)); A=np.array([r[2:] for r in rep]); print(len({r[0] for r in rep}),'ramps; of %.0f km of ramp edge %.1f km were silent, %.1f km of that now from the survey'%tuple((A.sum(0)/1000).tolist()))
