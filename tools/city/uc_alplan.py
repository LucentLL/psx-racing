# uc/alplan.py DATA(outlines) PAINTPLAN_IN PAINTPLAN_OUT s0 s1 : LANES' paint and MEDIANS' crosswalks and bars of one stretch into the paint plan: zones (the band of the surface, its legs), shapes, lane middles, bars; uc/ow117/al_cw.json = crosswalks for the walk file
import os,sys,json,struct,types,numpy as np; os.environ['OWEND']='4300'; A=sys.argv; sys.path[:0]=['uc','.']; import ow,olblock as O; from shapely.geometry import Polygon,LineString,Point; import shapely
sys.path.insert(0,r'D:\Claude Code\wt\ground\tools\city\roadpaint'); sys.modules['paintzones']=types.ModuleType('paintzones'); sys.modules['paintzones'].ZONES={}; sys.argv=['x','y']; import paintplan as pp,plan_bytes as pb; sys.argv=A
s0,s1=float(A[4]),float(A[5]); xy=ow.xy; h=.06; S=[]; Z=[]; trk=[]; B=[]; CW=[]; OWN=set(json.load(open('uc/ow117/al_own.json'))); BL=[b for b in O.read(A[1]+'/CityPlan/charlotte_outlines.bytes')[1] if b['own'] in OWN]; MB='C:/Users/mcgee/PSXWork/batch1/'
RG=[ow.sy(np.asarray(LineString(b['ring']+b['ring'][:1]).segmentize(1.5).coords)) for b in BL]; g=np.arange(s0,s1+.1,1.)
AP=np.vstack(RG); AP=AP[np.isfinite(AP[:,0])]
def side(sg):
    P=AP[(AP[:,1]>17.5) if sg>0 else (AP[:,1]<-2.8)]; y=np.array([min((sg*q for q in P[abs(P[:,0]-s)<1.6][:,1]),default=np.nan) for s in g]); w=np.array([np.nanmin(y[max(0,i-24):i+25]) for i in range(len(y))]); ok=np.isfinite(y)&(y<w+1.3); return sg*np.interp(g,g[ok],y[ok])
YN,YS=side(1),side(-1); top=lambda s:float(np.interp(s,g,YN)); bot=lambda s:float(np.interp(s,g,YS)); print('north curb %.1f to %.1f, south %.1f to %.1f'%(YN.min(),YN.max(),YS.min(),YS.max()))
zone=lambda P: Z.append(pb.ccw(np.asarray(P,float))[0])
E_=np.append(np.arange(s0,s1-6,15.),s1)
for a,b in zip(E_,E_[1:]): zone(xy([(a,bot(a)-1),(b,bot(b)-1),(b,top(b)+1),(a,top(a)+1)]))
band=Polygon(xy([(s,bot(s)-.7) for s in g[::4]]+[(s,top(s)+.7) for s in g[::4]][::-1])).buffer(0); legs=0
for b in BL:
    d=Polygon(b['ring']).buffer(0).difference(band)
    for q in getattr(d,'geoms',[d]):
        if q.geom_type=='Polygon' and q.area>12: c=np.asarray(shapely.simplify(q.convex_hull.buffer(1.,join_style='mitre'),.3).exterior.coords)[:-1]; zone(c); legs+=1
L=json.load(open(MB+'from_lanes/albemarle_paint/albemarle_strips.json')); LN=[]; cnt={}; on=dict(broken=(3.05,12.2),dots=(.9,3.6)); arr_=dict(left='L',through='T',right='R'); arr_['through right']='TR'; arr_['through left']='TL'; miss=set()
def along(P,sty,w,c):
    P=np.asarray(P,float); l=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=lambda u:np.array([np.interp(u,l,P[:,0]),np.interp(u,l,P[:,1])]); a_,p_=on.get(sty,(l[-1],l[-1]+1)); u=0.
    while u<l[-1]-.3: e=min(u+a_,l[-1]); S.extend(pb.strips(np.array([q(v) for v in np.linspace(u,e,max(2,int((e-u)/5)+1))]),0,w,c)); u+=p_
for r in L:
    P=np.array(r['pts'],float); q=ow.sy(P); k=np.isfinite(q[:,0])&(q[:,0]>=s0)&(q[:,0]<=s1)&(abs(q[:,1]-7)<60)
    if not k.any(): continue
    kd=r['kind']; cnt[kd]=cnt.get(kd,0)+1
    if kd=='arrow':
        d=np.array(r['dir'],float); d/=np.hypot(*d); n=np.array([-d[1],d[0]]); t=arr_.get(r['style'])
        if t is None: miss.add(r['style']); continue
        [S.append(pb.shape(0,np.array([P[0]+d*a+n*b for a,b in p]))) for p in pp.arrow(t)]; continue
    if kd=='word':
        d=np.array(r['dir'],float); d/=np.hypot(*d); n=np.array([-d[1],d[0]]); tx=r['style']; H=2.44 if tx=='ONLY' else 3.05; W=.42 if tx=='ONLY' else .8; gap=.14 if tx=='ONLY' else .3; x_=(len(tx)*W+(len(tx)-1)*gap)/2
        for ch in tx:
            for a,b,c,e in pp.GL[ch]:
                p=np.array([(b-.5)*H,x_-a*W]); u=np.array([(e-.5)*H,x_-c*W]); t=u-p; t=t/np.hypot(*t); m=np.array([-t[1],t[0]])*np.array([.12 if abs(t[1])>.5 else .06,.05]); S.append(pb.shape(0,np.array([P[0]+d*v[0]+n*v[1] for v in(p+m,u+m,u-m,p-m)])))
            x_-=W+gap
        continue
    if kd=='stop bar': continue
    if k.sum()<2: continue
    i=np.flatnonzero(k); i=max(np.split(i,np.flatnonzero(np.diff(i)>1)+1),key=len); P,q=P[i],q[i]; along(P,r['style'],max(h,r['width']/2),1 if r['col']=='y' else 0)
    if ('line' in kd or 'open' in kd or 'turn' in kd or 'gore' in kd) and 'beside' not in kd and len(P)>4: LN.append(q)
C=json.load(open(MB+'from_medians/albemarle/crossings.json'))
for x in C['stop_bars']:
    q=ow.sy([x['p0'],x['p1']])
    if np.isfinite(q).all() and s0<q[:,0].mean()<s1: P=np.array([x['p0'],x['p1']],float); S.extend(pb.strips(P,0,x['width']/2,0)); B.append(P)
for x in C['crosswalks']:
    q=ow.sy([x['p0'],x['p1']])
    if not(np.isfinite(q).all() and s0<q[:,0].mean()<s1): continue
    a,b=np.array(x['p0'],float),np.array(x['p1'],float); l=np.hypot(*(b-a)); e=(b-a)/l; t=np.array([-e[1],e[0]]); w=x['width']/2; CW.append([a.tolist(),b.tolist(),w])
    for sg in(-1,1): S.extend(pb.strips(np.array([a+t*sg*(w-.1),b+t*sg*(w-.1)]),0,.1,0))
    if x.get('look')=='two lines': continue
    n=max(2,int(round(l/1.35)))
    for i in range(n): c=a+e*(l*(i+.5)/n); S.append(pb.shape(0,np.array([c-e*.2+t*(w-.2),c+e*.2+t*(w-.2),c+e*.2-t*(w-.2),c-e*.2-t*(w-.2)])))
IS=[Polygon(q['ring']).buffer(0) for q in json.load(open('uc/ow117/al_isl.json'))]; T=shapely.STRtree(IS); G=np.arange(s0+1,s1,3.); rows=[]
for s in G:   # lane middles: between neighbors among curb, lines, median, 2.6 to 5 m apart
    m=LineString(xy([(s,bot(s)),(s,top(s))])); y=[(bot(s),'c'),(top(s),'c')]; v=[]
    for j in T.query(m,predicate='intersects'):
        z=m.intersection(IS[j]); 
        if z.length>.2: u=ow.sy(np.asarray(z.coords) if z.geom_type=='LineString' else np.vstack([np.asarray(w.coords) for w in z.geoms])); v.append((float(u[:,1].min()),float(u[:,1].max())))
    v.sort(); merged=[]
    for a_,b_ in v:
        if merged and a_-merged[-1][1]<.3: merged[-1][1]=max(b_,merged[-1][1])
        else: merged.append([a_,b_])
    for a_,b_ in merged: y+=[(a_,'m'),(b_,'M')]
    for q in LN:
        if q[:,0].min()-.5<=s<=q[:,0].max()+.5: o=np.argsort(q[:,0]); y.append((float(np.interp(s,q[o,0],q[o,1])),'l'))
    y.sort(); o=[]
    for (a_,ka),(b_,kb) in zip(y,y[1:]):
        if ka=='m' and kb=='M': continue
        if 2.6<=b_-a_<=5.: o.append(.5*(a_+b_))
    rows.append(o)
run=[]; fin=[]
for s,o in zip(G,rows):
    use=set()
    for t in sorted(run,key=lambda t:s-t[-1][0]):
        gap=s-t[-1][0]; c=[(abs(y-t[-1][1]),i) for i,y in enumerate(o) if i not in use and abs(y-t[-1][1])<(.9 if gap<10 else 1.6)]
        if c: i=min(c)[1]; use.add(i); t.append((s,o[i]))
    for i,y in enumerate(o):
        if i not in use: run.append([(s,y)])
    fin+=[t for t in run if s-t[-1][0]>48]; run=[t for t in run if s-t[-1][0]<=48]
fin+=run; nt=0
for t in fin:
    if t[-1][0]-t[0][0]<24: continue
    a=np.array(t); u=np.arange(a[0,0],a[-1,0]+.1,6.); sm=np.interp(u,a[:,0],np.convolve(np.pad(a[:,1],2,'edge'),np.ones(5)/5,'valid')); trk.append(xy(np.c_[u,sm])); nt+=1
print('kinds',cnt,'left out',miss); print('lane middles',nt,'zones',len(Z),'of them legs',legs,'shapes',len(S),'bars',len(B),'crosswalks',len(CW)); bad={i for i,x in enumerate(S) if not Polygon(x[1]).is_valid or Polygon(x[1]).area<1e-4}; print('bad shapes',len(bad)); S=[x for i,x in enumerate(S) if i not in bad]
def rec(c,q,at,d,hw,v0): q,_=pb.ccw(np.asarray(q)); return struct.pack('<BB',len(q),c)+b''.join(struct.pack('<2f',*p) for p in q)+struct.pack('<6f',*at,*d,hw,v0)
def split(b):
    p=8; o=[]
    for _ in range(2):
        n,=struct.unpack_from('<i',b,p); p+=4; l=[]
        for i in range(n): c=b[p]; z=2+8*c+24; l.append(b[p:p+z]); p+=z
        o.append(l)
    for _ in range(4):
        n,=struct.unpack_from('<i',b,p) if p<len(b) else (0,); p+=4; l=[]
        for i in range(n): c,=struct.unpack_from('<i',b,p); l.append(b[p:p+4+8*c]); p+=4+8*c
        o.append(l)
    return o
o=split(open(A[2],'rb').read()); print('plan before',[len(x) for x in o]); cv=lambda P:struct.pack('<i',len(P))+b''.join(struct.pack('<2f',*p) for p in P); bx=lambda r:np.frombuffer(r[2:2+8*r[0]],'<f4').reshape(-1,2).mean(0); bd=band.buffer(20)
near=[[r for r in l if bd.contains(Point(bx(r)))] for l in o[:2]]; print('in the plan here already',[len(x) for x in near])
o[0]+=[rec(0,z,z[0],np.array([1.,0]),1.,0.) for z in Z]; o[1]+=[rec(*x) for x in S]; o[3]+=[cv(P) for P in trk]; o[4]+=[cv(P) for P in B]
open(A[3],'wb').write(b'PPLN'+struct.pack('<i',1)+b''.join(struct.pack('<i',len(l))+b''.join(l) for l in o)); json.dump(CW,open('uc/ow117/al_cw.json','w'))
import pickle; pickle.dump(dict(S=[(x[0],np.asarray(x[1])) for x in S],Z=Z,trk=trk,B=B),open('uc/ow117/al_plan.pkl','wb')); print('plan now',[len(x) for x in o])
