# ramp_width.py CITY.bytes SURVEY.gpkg OUT.bytes LIST.tsv [--races ramps145.tsv] [ramp ..] : both pavement edges of the freeway ramps from the county's survey, off the map's line, every 5 m,
# and the place of their lanes between them -> Resources/charlotte_rampwidth.bytes ("RMPW" v1, read by CityMeshes.RampWidth.cs, PSX_CITY_RAMPWIDTH=1)
# Only ramps that are wider than the game's and measured on at least 40 percent of their length; a gap up to 60 m between two measured stretches is bridged; elsewhere nothing is written
# (today's width stays, eased). LIST names every ramp and why it keeps its width. The survey itself never enters the repo or a player.
import os,sys,struct,csv,numpy as np; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import county_pavement as cp; from shapely.geometry import LineString,Point; from shapely.ops import unary_union
A=sys.argv[1:]; T={}
if '--races' in A: i=A.index('--races'); T={int(r['ramp']):r for r in csv.DictReader(open(A[i+1]),delimiter='\t')}; del A[i:i+2]
PL={}
if '--lines' in A:      # the two painted edge lines of a ramp, read by a program on the photos on disk (ramp_lines.py): where both are clear, the lanes lie in their middle
    i=A.index('--lines'); PL={int(r['ramp']):(float(r['left_shoulder_ft'])/3.28084,float(r['right_shoulder_ft'])/3.28084) for r in csv.DictReader(open(A[i+1]),delimiter='\t') if float(r['bright_left'])>6 and float(r['bright_right'])>6 and (12 if r['lanes']=='1' else 20)<=float(r['painted_ft'])<=(24 if r['lanes']=='1' else 30)}; del A[i:i+2]
CITY,GPKG,OUT,LST=A[:4]; ONLY=set(map(int,A[4:])); G=cp.County(GPKG); F=3.28084; E=[]
for i,e in enumerate(cp.read_map(CITY)[2]): p=np.asarray(e['pts'],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; E.append(dict(i=i,pts=p,d=d,L=float(d[-1]),**{k:e[k] for k in ('a','b','cls','link','bridge','lanes','width')}))
at=lambda p,d,s:np.c_[np.interp(s,d,p[:,0]),np.interp(s,d,p[:,1])]
def med(v,k):
    o=np.full(len(v),np.nan)
    for i in range(len(v)):
        w=v[max(0,i-k):i+k+1]; w=w[np.isfinite(w)]
        if len(w)>=3: o[i]=np.median(w)
    return o
def runs(ok):
    i=0
    while i<len(ok):
        if not ok[i]: i+=1; continue
        j=i
        while j+1<len(ok) and ok[j+1]: j+=1
        yield i,j; i=j+1
# (12-28) where the line of another road lies in the same pavement (a merge, two ramps side by side) the width is that of both: not this ramp's, not used
from scipy.spatial import cKDTree
_P=[]; _I=[]
for e in E: v=np.arange(0,e['L']+.01,3.); _P.append(at(e['pts'],e['d'],v)); _I+=[e['i']]*len(v)
_P=np.concatenate(_P); _T=cKDTree(_P)
def shared(i,m,t,n,l,r):
    for j in _T.query_ball_point(m,max(l,r)+2):
        if _I[j]==i: continue
        w=_P[j]-m
        if abs(w@t)<2 and -r+.3<w@n<l-.3 and abs(w@n)>.8: return True
    return False
REC=[]; L=[]; ST={}
for q in E:
    if q['cls']!=5 or not q['link'] or ONLY and q['i'] not in ONLY: continue
    i=q['i']; today=q['width']; Len=float(q['L']); r=T.get(i); race=r['races'] if r else ''; mid=q['pts'][len(q['pts'])//2]
    def no(why): L.append((i,q['lanes'],round(Len*F),today*F,'','','',race,why,mid[0],mid[-1]))
    if q['bridge']: no('bridge'); continue
    S=np.arange(0,Len+.01,5.); 
    if len(S)<4: no('shorter than 50 ft'); continue
    c=np.array([at(q['pts'],q['d'],np.array([s]))[0] for s in S]); a=np.array([at(q['pts'],q['d'],np.array([max(0,s-1),min(Len,s+1)])) for s in S]); t=a[:,1]-a[:,0]; t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]
    g=[x for s,_,x in G.query(c[:,0].min()-22,c[:,1].min()-22,c[:,0].max()+22,c[:,1].max()+22) if s!='Sidewalk']; U=unary_union([x.buffer(.05) for x in g]) if g else None; lf=np.full(len(S),np.nan); rt=lf.copy()
    if U is None: no('not in the survey'); continue
    for k,(m,v) in enumerate(zip(c,n)):
        x=LineString([m-v*20,m+v*20]).intersection(U); d=[y for y in getattr(x,'geoms',[x]) if y.geom_type=='LineString' and y.length>1 and y.distance(Point(m))<1.5]
        if not d: continue
        y=max(d,key=lambda y:y.length)
        if y.length<14.5: u=[float(np.dot(np.array(p[:2])-m,v)) for p in (y.coords[0],y.coords[-1])]; lf[k],rt[k]=max(u)-.05,-min(u)-.05
        if np.isfinite(lf[k]) and shared(i,m,t[k],v,lf[k],rt[k]): lf[k]=rt[k]=np.nan
    raw=np.isfinite(lf).mean(); ML,MR=med(lf,4),med(rt,4); bad=~((np.abs(lf-ML)<.6)&(np.abs(rt-MR)<.6)); lf[bad]=np.nan; rt[bad]=np.nan; ok=np.isfinite(lf); used=ok.mean()
    if used<.4: no('measured on %.0f percent of its length'%(100*raw)); continue
    w=np.median(lf[ok]+rt[ok])
    if w<today+.3: no('not wider in the survey (%.1f ft)'%(w*F)); continue
    R=list(runs(ok)); R=[r_ for r_ in R if r_[1]-r_[0]>=2]; J=[]
    for x in R:
        if J and (x[0]-J[-1][1])*5<=60: J[-1]=(J[-1][0],x[1])
        else: J.append(x)
    J=[x for x in J if (x[1]-x[0])*5>=20]
    if not J: no('only scattered points'); continue
    for x0,x1 in J:
        k=np.arange(x0,x1+1); v=ok[k]; V=[]
        for arr in (lf,rt):
            z=np.interp(k,k[v],arr[k[v]]); z=med(z,2) if len(z)>5 else z; z=np.where(np.isfinite(z),z,np.interp(k,k[v],arr[k[v]])); V.append(np.array([z[max(0,j-min(j,len(z)-1-j,3)):j+min(j,len(z)-1-j,3)+1].mean() for j in range(len(z))]))
        ST.setdefault(i,[]).append([S[k].astype(float),*V])
    half=q['lanes']*3.66/2; L.append((i,q['lanes'],round(Len*F),today*F,w*F,np.median(lf[ok])*F,np.median(rt[ok])*F,race,'from the survey, %.0f percent of its length'%(100*sum((x[1]-x[0])*5 for x in J)/Len),mid[0],mid[-1]))
# ends: two ramp pieces that meet end to end share one value there; toward anything else the ramp comes back to today's width over its last 25 m
NEAR=16.; at_node={}
for i,l in ST.items():
    q=E[i]
    for j,(s_,a_,b_) in enumerate(l):
        if s_[0]<NEAR: at_node.setdefault(q['a'],[]).append((i,j,0))
        if s_[-1]>q['L']-NEAR: at_node.setdefault(q['b'],[]).append((i,j,1))
deg={}
for q in E:
    for n in (q['a'],q['b']): deg[n]=deg.get(n,0)+1
shared=0
for n,v in list(at_node.items()):
    if deg[n]==2 and len(v)==2 and E[v[0][0]]['lanes']==E[v[1][0]]['lanes']:
        W=[]
        for i,j,e in v: s_,a_,b_=ST[i][j]; k=-1 if e else 0; W.append((a_[k],b_[k]) if v[0][2]!=v[1][2] or (i,j,e)==v[0] else (b_[k],a_[k]))
        m=np.mean(W,0); shared+=1
        for (i,j,e),flip in zip(v,(False,v[0][2]==v[1][2])):
            s_,a_,b_=ST[i][j]; t=m[::-1] if flip else m; T_=E[i]['L'] if e else 0.
            if e: ST[i][j]=[np.r_[s_[s_<T_-2],T_],np.r_[a_[s_<T_-2],t[0]],np.r_[b_[s_<T_-2],t[1]]]
            else: ST[i][j]=[np.r_[0.,s_[s_>2]],np.r_[t[0],a_[s_>2]],np.r_[t[1],b_[s_>2]]]
    else:
        for i,j,e in v:
            if ST[i][j] is None: continue
            s_,a_,b_=ST[i][j]; k=s_<=E[i]['L']-25 if e else s_>=25; ST[i][j]=[s_[k],a_[k],b_[k]] if k.sum()>=3 else None
RATE=27.   # the lanes move aside one foot in 27
for i,l in ST.items():
    q=E[i]; l=[x for x in l if x is not None]; Len=float(q['L']); lanes=q['lanes']*3.66
    if not l: continue
    for s_,a_,b_ in l:
        for side,z in ((0,a_),(1,b_)): REC.append((i,side,[(float(x),float(y)) for x,y in zip(s_,z)]))
    ks=np.concatenate([x[0] for x in l]); mid=[]
    for s_,a_,b_ in l:
        X=np.maximum(0,a_+b_-lanes); r_=np.minimum(3.5,.72*X); lef=np.minimum(2.2,X-r_)   # two lanes: right shoulder up to 11.5 ft, left up to 7 (photo: 35 ramps, 10.1 and 4.9 ft in the middle of the list)
        if i in PL: lef,r_=PL[i]
        elif q['lanes']==1: lef=r_=0.      # one lane: 99 ramps on the photo have 3.8 ft on either side and 17 ft between the lines (12-28; before, the lanes were pushed 5 ft too far left by the rule for two)
        mid+=list(((a_-lef)-(b_-r_))/2)
    ends=[x for x in (0.,Len) if not np.any(np.abs(ks-x)<.01)]; ss=np.arange(0,Len+.01,5.); ss=np.r_[ss[ss<Len-1],Len]; m=np.interp(ss,ks,mid); m=np.array([m[max(0,j-min(j,len(m)-1-j,4)):j+min(j,len(m)-1-j,4)+1].mean() for j in range(len(m))])
    for x in ends: c_=np.abs(ss-x)/RATE; m=np.clip(m,-c_,c_)
    for _ in range(3):   # nowhere faster than that
        for j in range(1,len(m)): d_=(ss[j]-ss[j-1])/RATE; m[j]=np.clip(m[j],m[j-1]-d_,m[j-1]+d_)
        for j in range(len(m)-2,-1,-1): d_=(ss[j+1]-ss[j])/RATE; m[j]=np.clip(m[j],m[j+1]-d_,m[j+1]+d_)
    REC.append((i,2,[(float(x),float(y)) for x,y in zip(ss,m)]))
    if ONLY: print(i,'lanes %+.2f .. %+.2f m left of the line'%(m.min(),m.max()),'stretches',[(round(float(x[0][0])),round(float(x[0][-1]))) for x in l],'of',round(Len),'tight to an edge (under 1.6 ft) at',int(sum(((a_-np.interp(s_,ss,m)-lanes/2)<.5).sum()+((b_+np.interp(s_,ss,m)-lanes/2)<.5).sum() for s_,a_,b_ in l)),'points')
print('ends shared by two ramps:',shared)
b=struct.pack('<Iii',0x524d5057,1,len(REC))+b''.join(struct.pack('<iBH',e,s,len(v))+b''.join(struct.pack('<ff',*p) for p in v) for e,s,v in REC); open(OUT,'wb').write(b)
L.sort(key=lambda r:(not r[7],-r[2])); f=lambda v:'%.1f'%v if v!='' else ''
open(LST,'w').write('ramp\tlanes\tlength_ft\ttoday_ft\tsurvey_ft\tleft_ft\tright_ft\traces\twhat\tx\tz\n'+''.join('%d\t%d\t%d\t%.1f\t%s\t%s\t%s\t%s\t%s\t%.1f\t%.1f\n'%(r[0],r[1],r[2],r[3],f(r[4]),f(r[5]),f(r[6]),*r[7:]) for r in L)); done=[r for r in L if r[4]!='']
print(len(L),'ramps,',len(done),'widened,',len(L)-len(done),'keep today\'s width;',len(b),'bytes'); from collections import Counter; print(Counter(r[8].split(' (')[0].split(' on ')[0] for r in L if r[4]=='').most_common())
for r in done[:18]: print(r[0],r[1],'lanes, today %.1f, survey %.1f ft: left %.1f right %.1f of the line; %s %s'%(r[3],r[4],r[5],r[6],r[7],r[8]))
