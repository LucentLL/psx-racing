# uc/owplan.py DATA OUTDIR : the owner's stretch from the coordinator's trace: islands (uc/ow_isl.json), driveway aprons (uc/ow_drv.json), paint (zones, shapes, lanes, bars -> charlotte_paintplan.bytes) ; survey holes taken whole where the trace shows only their beginning
import sys,json,struct,math,numpy as np,shapely,importlib.util as iu; sys.path[:0]=['uc','.']; import ow; from shapely.geometry import Polygon,Point
DATA,OUT=sys.argv[1:3]; T=ow.trace(); xy=ow.xy
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/pc152/trace/survey.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV)
rw=SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',6150,1500,7300,2600,('subtheme',)); U=shapely.union_all([g for g,s in rw if s=='Edge-of-Pavement'])
H=[Polygon(r) for p in getattr(U,'geoms',[U]) for r in p.interiors]
def hole(s,y): q=Point(*xy((s,y))[0]); h=min((h for h in H if h.area<2e4),key=lambda h:h.distance(q)); assert h.distance(q)<3,(s,y,h.distance(q)); return h
dens=lambda P,step=4: [((a[0]+(b[0]-a[0])*i/n),(a[1]+(b[1]-a[1])*i/n)) for a,b in zip(P,P[1:]) for n in [max(1,int(math.hypot(b[0]-a[0],b[1]-a[1])//step))] for i in range(n)]+[P[-1]]
ring=lambda P: [tuple(map(float,q)) for q in xy(dens(list(P)+[P[0]])[:-1])]
I=[dict(name='M1',kind='concrete',ring=ring(T['rnd'](T['M1'],2)))]
A=T['M2a']; k=[i for i,p in enumerate(A) if p[0]==693]; I.append(dict(name='M2a',kind='concrete',ring=ring(A)))
g=hole(760,7); hy=ow.sy([(x,z) for x,z in g.exterior.coords]); print('the grass median in the survey: s %.0f to %.0f'%(np.nanmin(hy[:,0]),np.nanmax(hy[:,0])),'area %.0f'%g.area)
gs=Polygon(ow.sy(np.vstack([np.asarray(g.exterior.segmentize(2.).coords)])))
def cut_(P,s_):
    l=P.intersection(shapely.LineString([(s_,-30),(s_,40)])); return (np.nan,np.nan) if l.is_empty else (l.bounds[1],l.bounds[3])
SS=np.arange(693,919,2.); srv=np.array([cut_(gs,s_) for s_ in SS]); hand_t=np.interp(SS,[693,700,710],[8.9,9.6,9.9]); hand_b=np.full(len(SS),4.9); f=np.clip((SS-698)/50.,0,1); f=f*f*(3-2*f); ok=np.isfinite(srv[:,0]); f=np.where(ok,f,0)
top_=hand_t*(1-f)+np.where(ok,srv[:,1],0)*f; bot_=hand_b*(1-f)+np.where(ok,srv[:,0],0)*f; print('grass median, survey against trace at 700, 716, 730, 750, 800:',[(int(q),*np.round(srv[int((q-693)//2)],1),round(float(top_[int((q-693)//2)]),1),round(float(bot_[int((q-693)//2)]),1)) for q in(700,716,730,750,800)])
use=ok|(SS<720); med=[(a_,c_) for a_,c_ in zip(SS[use],top_[use])]+[(a_,c_) for a_,c_ in zip(SS[use][::-1],bot_[use][::-1])]
I.append(dict(name='M2b',kind='grass',ring=[tuple(map(float,q)) for q in np.asarray(Polygon(xy(med)).simplify(.03).exterior.coords)[:-1]]))
for nm,s,y in(('SIDE',591.5,38),('SIDES',583,-30)): h=hole(s,y); I.append(dict(name=nm,kind='grass',ring=[tuple(p) for p in np.asarray(h.simplify(.05).exterior.coords)[:-1]])); q=ow.sy(h.exterior.coords[:]); print(nm,'survey y %.0f to %.0f, area %.0f'%(np.nanmin(q[:,1]),np.nanmax(q[:,1]),h.area),'trace overlap %.2f'%(Polygon(xy(T['rnd'](T[nm],2))).intersection(h).area/Polygon(xy(T['rnd'](T[nm],2))).area))
for q in I: q.update(source='eye',sheet=True,ring=[[round(float(a),3),round(float(b),3)] for a,b in q['ring']])
json.dump(I,open('uc/ow_isl.json','w'))
D=[]; FAR=[]
for d in T['DRV']:
    P=Polygon(xy(d)).buffer(0); c=np.array(d); mid=c[:,0].mean(); up=c[:,1].mean()>7
    if 330<mid<350 and not up: continue
    if d[0][0]==399: continue   # (a lot's strip behind the sidewalk, the curb goes on past it)
    f=max(range(len(d)),key=lambda i:abs((d[i][1]+d[(i+1)%len(d)][1])/2-7)); FAR.append(xy([d[f],d[(f+1)%len(d)]]).round(3).tolist())
    # from 1.5 m inside the road to where the apron meets the lot
    curb=min(d,key=lambda q:abs(q[1]-7)); D.append(shapely.union_all([P,Polygon(xy([(min(c[:2,0]),c[:2,1].mean()+(-1.5 if up else 1.5)),(max(c[:2,0]),c[:2,1].mean()+(-1.5 if up else 1.5)),tuple(c[1]),tuple(c[0])])).buffer(.05)]))
json.dump([np.asarray(p.exterior.coords).round(2).tolist() for p in D for p in getattr(p,'geoms',[p])],open('uc/ow_drv.json','w')); json.dump(FAR,open('uc/ow_far.json','w')); print(len(I),'islands',len(D),'aprons')
# ---- paint
sys.path.insert(0,r'D:\Claude Code\wt\ground\tools\city\roadpaint'); import types; sys.modules['paintzones']=types.ModuleType('paintzones'); sys.modules['paintzones'].ZONES={}; av=sys.argv; sys.argv=['x','y']; import paintplan as pp,plan_bytes as pb; sys.argv=av
S=[]; h=.06; Z=[]
line=lambda a,ya,b,yb: xy(dens([(a,ya),(b,yb)],5))
def solid(a,ya,b,yb,c=0,w=h): S.extend(pb.strips(line(a,ya,b,yb),0,w,c))
def broken(y0,a,b,y1,on,per):
    t=a
    while t<b-.3: e=min(t+on,b); f=lambda v:y0+(y1-y0)*(v-a)/(b-a); solid(t,f(t),e,f(e)); t+=per
# the main road's lines are the lane agent's (fitted between the surveyed curbs), every item in its own style
LA=json.load(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/albemarle_paint/albemarle_strips.json')); on=dict(broken=(3.05,12.2),dots=(.9,3.6))
def along(P,sty):
    P=np.asarray(P,float); L=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=lambda u:np.array([np.interp(u,L,P[:,0]),np.interp(u,L,P[:,1])]); a_,p_=on.get(sty,(L[-1],L[-1]+1)); u=0.
    while u<L[-1]-.3: e=min(u+a_,L[-1]); S.extend(pb.strips(np.array([q(v) for v in np.linspace(u,e,max(2,int((e-u)/5)+1))]),0,h,0)); u+=p_
nl=0
for r in LA:
    if r['col']!='w' or 'line' not in r['kind'] and 'opens' not in r['kind'] and r['kind']!='turn lane' or len(r['pts'])<2: continue
    P=np.array(r['pts'],float); q=ow.sy(P); k=np.isfinite(q[:,0])&(q[:,0]>=264)&(q[:,0]<=800.6)&(np.abs(q[:,1]-7)<25)&(P[:,0]>6370)&(P[:,0]<6930)&(P[:,1]>2040)&(P[:,1]<2140)
    if k.sum()<2: continue
    P,q=P[k],q[k]; o_=np.argsort(q[:,0]); P,q=P[o_],q[o_]; nl+=1; sv=q[:,0]; print('  lane agent:',r['kind'],r['style'],'%.0f..%.0f'%(sv[0],sv[-1])); cut=lambda lo,hi,st:along(P[(sv>=lo)&(sv<=hi)],st) if ((sv>=lo)&(sv<=hi)).sum()>1 else None
    if 'dashes' in r:   # (LANES, 12-31 08:40: the painted pieces themselves, one count per direction; drawn as they are)
        for d in r['dashes']:
            d=np.array(d,float); v=ow.sy(d); 
            if np.isfinite(v).all() and v[:,0].min()>=263.9 and v[:,0].max()<=800.7 and abs(v[:,1]-7).max()<25 and d[:,1].min()>2040 and d[:,1].max()<2140: S.extend(pb.strips(d,0,h,0))
        continue
    along(P,r['style'])   # (LANES, 12-31 07:50: every item in its own style; solid only where the photo has it solid)
assert nl==19,nl
def yel(P,off): S.extend(pb.strips(xy(dens([(s,y+off) for s,y in P],5)),0,h,1))
# (05:35: no yellow line beside the medians on the photo, 262 to 800 m read at 14 px per meter)
A2=[(p[0],p[1]+.35) for p in T['M2a'][1:8] if p[0]<692]+[(a_,c_+.35) for a_,c_ in zip(SS,top_) if a_<=802]; A2=[p for p in A2 if p[0]>=604]; A2.sort(); k_=np.array(A2); g_=np.arange(604,802.1,2.); yy=np.interp(g_,k_[:,0],k_[:,1]); w_=np.exp(-.5*(np.arange(-6,7)/2.5)**2); w_/=w_.sum(); yy=np.convolve(np.pad(yy,6,'edge'),w_,'valid')
B2=np.interp(g_,np.r_[604,SS],np.r_[4.9,bot_])-.4; B2=np.convolve(np.pad(B2,6,'edge'),w_,'valid')
# the two side legs, read on the photo (city meters)
def arr(kind,x,z,d):
    d=np.array(d,float); d/=np.hypot(*d); n=np.array([-d[1],d[0]])
    for p in pp.arrow(kind,3): S.append(pb.shape(0,np.array([np.array([x,z])+d*a+n*b for a,b in p])))
pp.GL.update(U=[(0,1,0,0),(0,0,1,0),(1,0,1,1)],B=[(0,0,0,1),(0,1,.85,1),(.85,1,.85,.5),(0,.5,1,.5),(1,.5,1,0),(1,0,0,0)],S=[(1,1,0,1),(0,1,0,.5),(0,.5,1,.5),(1,.5,1,0),(1,0,0,0)])
nleg=0
for r in json.load(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/albemarle_paint/albemarle_legs.json')):   # (LANES, 12-31: the two legs at station 590, album 2,906; read on the photo)
    if r['leg'] not in('2906l','2906r') or r['kind']=='stop bar': continue
    P=np.array(r['pts'],float); nleg+=1; col=1 if r['col']=='y' else 0
    if r['kind']=='arrow': arr({'left':'L','through':'T','right':'R','through right':'TR','through left':'TL'}[r['style']],*P[0],r['dir']); continue
    if r['kind']=='word':
        d=np.array(r['dir'],float); d/=np.hypot(*d); n=np.array([-d[1],d[0]]); tx=r['style']; H=r.get('letter_height',2.44); W=r.get('letter_width',.42); g_l=r.get('letter_gap',.14); x_=(len(tx)*W+(len(tx)-1)*g_l)/2
        for ch in tx:
            for a,b,c,e in pp.GL[ch]:
                p_=np.array([(b-.5)*H,x_-a*W]); u_=np.array([(e-.5)*H,x_-c*W]); t_=u_-p_; t_=t_/np.hypot(*t_); m_=np.array([-t_[1],t_[0]])*np.array([.12 if abs(t_[1])>.5 else .06,.05]); S.append(pb.shape(0,np.array([P[0]+d*v[0]+n*v[1] for v in(p_+m_,u_+m_,u_-m_,p_-m_)])))
            x_-=W+g_l
        continue
    if 'dashes' in r:
        for d in r['dashes']: S.extend(pb.strips(np.array(d,float),0,h,col))
        continue
    for o_ in((-.1,.1) if r['style']=='double' else (0,)): g=np.gradient(P,axis=0); S.extend(pb.strips(P+np.c_[-g[:,1],g[:,0]]/np.hypot(*g.T)[:,None]*o_,0,.05 if o_ else h,col))
print('side legs at station 590:',nleg,'items'); assert nleg>=12,nleg
B=[]
for a,ya,b,yb in((562,-4.6,562,3.8),(605,6.9,605,20.2),(585.6,-12,594,-12),(579.8,30.2,587,28.7)): P=xy([(a,ya),(b,yb)]); S.extend(pb.strips(P,0,.3,0)); B.append(P)
CW=[]
def ladder(A,Bq,C,Dq,n):
    a,b,c,d=[xy(q)[0] for q in(A,Bq,C,Dq)]; CW.append(((a+c)/2,(b+d)/2,np.hypot(*(c-a))/2))
    for p,q in((a,b),(c,d)): S.extend(pb.strips(np.array([p,q]),0,.15,0))
    e=(b-a)/np.hypot(*(b-a)); w=.2; L=np.hypot(*(b-a))
    for i in range(n+1):
        f=min(max(i/n,w/L),1-w/L); p,q=a+(b-a)*f,c+(d-c)*f; t=(q-p)/np.hypot(*(q-p)); S.append(pb.shape(0,np.array([p-e*w+t*.15,p+e*w+t*.15,q+e*w-t*.15,q-e*w-t*.15])))
ladder((569.3,10.6),(571.7,19.6),(572.7,10.2),(575,19.6),6); ladder((565.2,-4.6),(568,7),(569.5,-4.6),(571.8,7),6); ladder((578,24.4),(597.3,24.5),(579.3,27),(596.6,27),12); ladder((596.2,-5.1),(596.2,23.4),(599.1,-5.1),(599.1,22.9),15); ladder((570.6,-10),(595.4,-8.7),(570.4,-6.6),(595.4,-5.7),16)
def arrow(kind,s,y,d):
    c=xy((s,y))[0]; t=(xy((s+1,y))[0]-c)*d; t/=np.hypot(*t); n=np.array([-t[1],t[0]])
    for p in pp.arrow(kind,3): S.append(pb.shape(0,np.array([c+t*a+n*b for a,b in p])))
na=0
for r in LA:   # the main road's arrows: the lane agent's too
    if r['kind']!='arrow' or 'Albemarle' not in r['road']: continue
    a_,b_=ow.sy(np.array(r['pts'],float))[0]
    if not(264<=a_<=800 and abs(b_-7)<14): continue
    arr(dict(left='L',through='T',right='R').get(r['style'],'TR' if 'right' in r['style'] else 'TL'),*r['pts'][0],r['dir']); na+=1; print('  arrow',r['style'],'%.0f %.1f'%(a_,b_))
assert na==10,na
zone=lambda q: Z.append(pb.ccw(xy(q))[0])
top=lambda s: float(np.interp(s,[262,280,300,320,340,352,400,439,466,535,573,602,610,802],[37,33,29.5,26,23,21.8,21.6,21.6,21.6,22.2,23,23.5,22.8,22.6]))
for a,b in zip(E:=list(np.arange(264,801,17.9))+[800.6],E[1:]): zone([(a,-6.6),(b,-6.6),(b,top(b)),(a,top(a))])
zone([(576,20),(601,20),(601,31.5),(576.5,31.5)]); zone([(576.5,31.5),(601,31.5),(607,55),(584,55)]); zone([(584,55),(607,55),(613,72),(591,72)]); zone([(570,-74),(598,-74),(599.5,-5),(566.5,-5)])
trk=[]; tr=lambda P: trk.append(xy(dens(P,6)))
E0=[(264,-3.),(455,-3.),(475,-3.35),(562,-3.6),(605,-3.45),(801,-3.45)]; E1=[(264,.5),(455,.5),(475,0),(562,-.5),(605,.15),(801,.15)]; E2=[(264,3.8),(445,3.8),(470,3.0),(562,2.8),(605,3.2),(801,3.2)]; E3=[(478,3.3),(500,5.4),(520,6.2),(563,6.3)]
[tr(P) for P in(E0,E1,E2,E3)]
W0=[(801,18.65),(605,18.5),(566,18.35),(470,17.45),(360,17.35),(340,17.9),(318,20.2),(290,22.6),(264,25.)]; W1=[(801,15.),(605,14.95),(566,14.4),(470,13.65),(355,13.55),(318,13.7),(264,14.)]; W2=[(801,11.65),(605,11.65),(566,10.9),(470,10.3),(355,10.),(264,10.1)]; W3=[(700,11.),(680,9.4),(655,8.6),(605,8.4)]
[tr(P) for P in(W0,W1,W2,W3)]; S=[(c,)+tuple(x) if 0 else (c,*x) for c,*x in S]
bad=[i for i,x in enumerate(S) if not Polygon(x[1]).is_valid or Polygon(x[1]).area<1e-4]; print(len(S),'shapes',len(bad),'bad',len(Z),'zones',len(trk),'lanes',len(B),'bars')
def rec(c,q,at,d,hw,v0): q,_=pb.ccw(np.asarray(q)); return struct.pack('<BB',len(q),c)+b''.join(struct.pack('<2f',*p) for p in q)+struct.pack('<6f',*at,*d,hw,v0)
R='Assets/PSXRacing/Resources/'; old=open(DATA+'/'+R+'charlotte_paintplan.bytes','rb').read(); assert old[:4]==b'PPLN'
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
    assert p>=len(b); return o
o=split(old); print('plan before',[len(x) for x in o]); cv=lambda P:struct.pack('<i',len(P))+b''.join(struct.pack('<2f',*p) for p in P)
bx=lambda r:np.frombuffer(r[2:2+8*r[0]],'<f4').reshape(-1,2).mean(0); lo,hi=np.array([6300,1900]),np.array([7300,2500]); assert not any(((bx(r)>lo)&(bx(r)<hi)).all() for r in o[0]),'there is paint in the plan here already'
o[0]+=[rec(0,z,z[0],np.array([1.,0]),1.,0.) for z in Z]; o[1]+=[rec(*x) for x in S]; o[3]+=[cv(P) for P in trk]; o[4]+=[cv(P) for P in B]
open(OUT+'/charlotte_paintplan.bytes','wb').write(b'PPLN'+struct.pack('<i',1)+b''.join(struct.pack('<i',len(l))+b''.join(l) for l in o)); json.dump([[list(map(float,a)),list(map(float,b)),float(w)] for a,b,w in CW],open('uc/ow_cw.json','w'))
import pickle; pickle.dump(dict(S=[(x[0],np.asarray(x[1])) for x in S],Z=Z,trk=trk,B=B,I=I),open('uc/ow_plan.pkl','wb'))
