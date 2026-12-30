# arrowtile.py BAKE_DIR WAYS LANEPLAN "STREET[;STREET]"|piece,piece OUT.tsv : every lane-use arrow in the finished tiles: place, lane, glyph (l, t, r and their mixtures), against the use of that lane.
#  An arrow = white triangles in the inner 2.7 m of a lane, one group 2.2 to 4.6 m long, whose shape fits one of the game's own glyphs (5 cm grid, overlap of at least 50 %), new shapes and old ones, both ways round.
#  Faults:  "not this lane's use"  the lane plan lets the lane do something else (turn-only bit, middle lane, through lane) and the photo's reading (rd10) does not name that turn either
#           "photo: other use"     the reading names another turn for this lane     "against the traffic"   the glyph points the wrong way
#           "laid by a rule"      no row of kind 30 stands behind it: nobody has seen it on the photo
#           "missing"              a row of kind 30 with no such arrow within 4 m    "beside the lane"  more than 0.6 m off its middle (0.9 m: turn arrows are drawn off the middle)
import sys,os,glob,collections,csv; BK,WY,PL,ST,OUT=sys.argv[1:6]; DBG=os.environ.get('DBG'); sys.argv=['x']; import streetnum as S,isl,numpy as np
from street import Lanes,rules
from scipy.spatial import cKDTree
from PIL import Image,ImageDraw
from scipy.ndimage import label
C='C:/Users/mcgee/PSXWork/medians145/cs'; c=S.city(); src=open(C+'/yelstep.py').read(); src=src[src.index('def tris(f):'):src.index('def stripes(f)')]; G=dict(np=np,zlib=__import__('zlib'),struct=__import__('struct')); exec(src,G); WH=collections.defaultdict(list)
for l in open(C+'/out/paintcols.tsv'):
    w=l.rstrip('\n').split('\t')
    if w[0]=='c' and w[2]=='0': WH[int(w[1])].append((float(w[3]),float(w[4])))
ids=[int(z) for z in ST.split(',')] if ST[0].isdigit() else [e['i'] for e in c.E if e['name'] in ST.split(';') and not e['link']]; I=set(ids)
src=open('linecheck.py').read(); exec(src[src.index('def lat('):src.index('def lines(')]); DD=dump(WY); pl=Lanes(PL); RW=[r for r in rules(pl)[0] if r[0] in I and r[3]==30]
# ---- the glyphs: triangles (x to the driver's right, y forward), length 3.66
H=3.66
def rect(x0,x1,y0,y1): return [(x0,y0),(x1,y0),(x1,y1),(x0,y1)]
def put(sh,ln,side,left=0.): y=.5*(H-ln); return [[(side*(left+p[k+1]),y+p[k]) for k in range(0,len(p),2)] for p in sh]
AT=[[0,-.93,.66,-.915,.66,-.615,0,-.63],[.66,-.915,1.1,-.8,1.1,-.48,.66,-.615],[1.1,-.8,1.45,-.585,1.45,.17,1.1,-.48],[1.45,-.585,1.66,-.3,1.66,.17,1.45,.17],[1.66,-.3,1.81,.17,1.66,.17],[.66,.17,2.56,.17,1.66,1.05]]
TH=[[0,-.13,1.95,-.13,1.95,.13,0,.13],[1.95,-.42,2.9,0,1.95,.42]]; SM=[[0,-.15,2.5,-.15,2.5,.15,0,.15],[2.5,-.42,3.6,0,2.5,.42]]; FK=[[0,-.15,1.27,-.15,1.27,.15,0,.15]]
BR=[[.85,.15,1.27,.15,1.27,.52],[1.27,.15,1.52,.35,1.52,.87,1.27,.52],[1.52,.35,1.7,.58,1.7,.87,1.52,.87],[1.7,.58,1.83,.87,1.7,.87],[.85,.87,2.5,.87,1.7,1.65]]
def new(L,T,R):
    if not L and not R: return put(TH,2.9,1)
    if not T and L!=R: return put(AT,2.56,-1 if L else 1)
    both=L and R; ln=3.6 if T else 2.5; be=0. if both else -.6; o=put(SM if T else FK,ln,-1 if L else 1,be)
    for on,sd in((L,-1),(R,1)):
        if on: o+=[[(sd*(.15+(sd*x-.15)*.83),y) if both else (x,y) for x,y in q] for q in put(BR,ln,sd,be)]
    return o
def old(L,T,R):
    if not T:
        a,b=H-1,H-.7; m=(a+b)/2; g=1 if L else -1; return [[(g*x,y) for x,y in q] for q in(rect(.4,.65,0,a),rect(-.05,.65,a,b),[(-.05,m-.5),(-.05,m+.5),(-.65,m)])]
    o=[rect(-.125,.125,0,H-.95),[(-.45,H-.95),(.45,H-.95),(0,H)]]; y0=.36*H; m=y0+.14
    for on,sd in((L,-1),(R,1)):
        if on: o+=[[(sd*x,y) for x,y in q] for q in(rect(.05,.72,y0,y0+.28),[(.72,m-.48),(1.25,m),(.72,m+.48)])]
    return o
K=20; NX,NY=int(4.4*K),int(5.2*K)
def ras(ps):   # polygons (x right, y forward; the middle at 0, H/2) on a 5 cm grid
    m=Image.new('L',(NX*4,NY*4)); d=ImageDraw.Draw(m)
    for q in ps: d.polygon([((x+2.2)*K*4,(y-H/2+2.6)*K*4) for x,y in q],fill=255)
    return np.array(m.resize((NX,NY),Image.BOX))>90
TP={}
for nm,g in(('l',(1,0,0)),('t',(0,1,0)),('r',(0,0,1)),('lt',(1,1,0)),('tr',(0,1,1)),('ltr',(1,1,1)),('lr',(1,0,1))):
    for w,f in((0,new),(1,old)):
        if w and nm=='lr': continue
        q=f(*g); TP[nm,w,1]=ras(q); TP[nm,w,-1]=ras([[(-x,H-y) for x,y in z] for z in q])
def best(M):
    o=('',0,1,0.); a=M.sum()
    for (nm,w,g),T in TP.items():
        if not .45<a/T.sum()<2.2: continue
        for dx in range(-14,15,2):
            for dy in range(-10,11,2):
                z=np.roll(T,(dy,dx),(0,1)); u=(M&z).sum(); q=u/(a+T.sum()-u)
                if q>o[1]: o=(nm,q,g,dx/K)
    return o
# ---- white triangles of the tiles about the street
P0=np.concatenate([np.array(c.P[i],float) for i in ids]); P0=np.concatenate([P0]+[np.array(DD[k][j])[:0] for k in DD for j in range(0)]); tl={(int(np.floor(x/256+.5))+a,int(np.floor(z/256+.5))+b) for x,z in P0 for a in(-1,0,1) for b in(-1,0,1)}; T=[]; have=0
for a,b in sorted(tl):
    f='%s/t%d_%d.bin'%(BK,a,b)
    if not os.path.exists(f): continue
    have+=1
    for m,s,t,u in G['tris'](f):
        ok=np.zeros(len(t),bool)
        for u0,u1 in WH.get(s,()): ok|=((u>u0-.0005)&(u<u1+.0005)).all(1)
        t=t[ok]; ar=np.abs((t[:,1,0]-t[:,0,0])*(t[:,2,2]-t[:,0,2])-(t[:,2,0]-t[:,0,0])*(t[:,1,2]-t[:,0,2]))/2; T.append(t[ar>2e-4][:,:,[0,2]])
T=np.concatenate(T) if T else np.zeros((0,3,2)); cen=T.mean(1); tree=cKDTree(cen); print('%d tiles, %d white triangles'%(have,len(T)))
def tokens(i,ab,s):
    for p in RD.get(i,()):
        if p[0]-.6<=s<=p[1]+.6 and p[2]!='J': q=[z for z in p[2].replace('##',' ').split() if z[0]==('>' if ab else '<')]; return q if ab else q[::-1]
    return None
RD=collections.defaultdict(list)
for i,v in S.load(sorted(glob.glob('rd10/*.txt'))).items():
    if i in I: RD[i]=[(r[0],r[1],r[2]) for r in sorted(v,key=lambda r:(r[4]!='third',r[4]!='ownr',r[3]=='U')) if '?' not in r[2]]
def parts(j,Vs,Vv):   # a group too long for one arrow (a dash or a line's end lies beside it): what hangs together on a 5 cm grid
    a,b,u=Vs[j].min(),Vs[j].max(),Vv[j].min(); W=Vv[j].max()-u
    if b-a<=4.6 or b-a>14 or W>5: return [j]
    m=Image.new('L',(int((b-a)*80)+8,int(W*80)+8)); d=ImageDraw.Draw(m)
    for t in j: d.polygon([((x-a)*80+4,(y-u)*80+4) for x,y in zip(Vs[t],Vv[t])],fill=255)
    M=label(np.array(m)[::2,::2]>0,np.ones((3,3)))[0]; o=collections.defaultdict(list)
    for t in j: o[M[min(int((Vv[t].mean()-u)*40+2),M.shape[0]-1),min(int((Vs[t].mean()-a)*40+2),M.shape[1]-1)]].append(t)
    return [np.array(q) for k,q in o.items() if k]
O=[]; FD=collections.defaultdict(list); BAD=collections.defaultdict(list); noti=[]
for i in ids:
    L=c.L[i]; GP=np.array(c.P[i],float); d=np.diff(GP,axis=0); l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; q=pl.r[i]; st=list(q[3:8]) if q[2]&8 else None
    LS=[]
    for ab in(True,False):
        v=[np.array(z) for z in DD.get((i,ab),[])]
        v.sort(key=lambda z:-np.mean(z[:,1])*(1 if ab else -1))   # leftmost in the direction of travel first
        LS+=[(ab,k,z) for k,z in enumerate(v)]
    if not LS: noti.append(i); continue
    if st and st[2]&15==2:
        f=[z for ab,k,z in LS if k==0]
        if len(f)==2: s=np.arange(0,L+.1,1.); LS.append((None,'middle',np.c_[s,(np.interp(s,*f[0].T)+np.interp(s,*f[1].T))/2]))
    pts=np.unique(np.concatenate(tree.query_ball_point(np.array([[np.interp(s,cu,GP[:,0]),np.interp(s,cu,GP[:,1])] for s in np.arange(0,L+4,4)]),24)).astype(int)) if len(T) else []
    if len(pts)==0: continue
    p=cen[pts]; tt=np.clip(((p[:,None]-GP[:-1])*d).sum(2)/l**2,0,1); qq=GP[:-1]+d*tt[...,None]; dd=np.hypot(qq[...,0]-p[:,None,0],qq[...,1]-p[:,None,1]); k=dd.argmin(1); r=np.arange(len(p)); u=d[k]/l[k][:,None]; w=p-GP[k]; al=(w*u).sum(1); s=cu[k]+al; v=u[:,0]*w[:,1]-u[:,1]*w[:,0]
    V=T[pts]-GP[k][:,None]; Vs=cu[k][:,None]+(V*u[:,None]).sum(2); Vv=u[:,None,0]*V[...,1]-u[:,None,1]*V[...,0]
    for ab,ln,z in LS:
        off=v-np.interp(s,z[:,0],z[:,1]); m=np.where((np.abs(off)<1.35)&(s>z[0,0]-1.5)&(s<z[-1,0]+1.5)&(s>-1.5)&(s<L+1.5))[0]
        if len(m)==0: continue
        lo,hi=Vs[m].min(1),Vs[m].max(1); o=np.argsort(lo); g=[[o[0]]]; e=hi[o[0]]
        for j in o[1:]:
            if lo[j]>e+.35: g.append([j]); e=hi[j]
            else: g[-1].append(j); e=max(e,hi[j])
        for j in [w for q in g for w in parts(m[q],Vs,Vv)]:
            a,b=Vs[j].min(),Vs[j].max()
            if DBG: print('group',i,ab,ln,'%.1f-%.1f'%(a,b),len(j))
            if not 2.2<=b-a<=4.6: continue
            s0=(a+b)/2; z0=float(np.interp(s0,z[:,0],z[:,1])); sg=-1 if ab is False else 1; M=ras([[(-sg*(vv-z0),sg*(ss-s0)+H/2) for ss,vv in zip(Vs[t],Vv[t])] for t in j]); nm,sc,way,dx=best(M)
            if DBG: print('   fit',nm,round(float(sc),2),way,round(dx,2),'white m2 %.2f'%(M.sum()/K/K))
            if sc<.5:
                if .6<M.sum()/K/K<1.9 and 2.8<b-a<4.3: BAD[i,ab].append((s0,ln))
                continue
            FD[i,ab].append((s0,ln,nm)); use=''; rl=not any(r[0]==i and (ab is None or r[1]==(0 if ab else 1)) and abs(r[4]-s0)<4 for r in RW)
            if ab is None: use='middle lane'
            elif st: use='turn only' if (st[3] if ab else st[4])>>ln&1 else 'through'
            tk=tokens(i,ab,s0) if ab is not None else None; n=sum(1 for x in LS if x[0]==ab); to=tk[ln] if tk and len(tk)==n else tk[ln+1] if tk and len(tk)==n+1 and st and st[2]&15==2 else None; F=[]
            if way<0 and ab is not None: F.append('against the traffic')
            turn=set(nm)&set('lr')
            if to is not None and 't' not in nm and turn-set(to): F.append('photo: other use')   # (a reading names only lanes that MUST turn; straight on and right is a through lane there)
            elif to is None and use=='through' and turn and 't' not in nm: F.append("not this lane's use")
            if use=='middle lane' and nm!='l': F.append("not this lane's use")
            if abs(dx)>.6: F.append('beside the lane')
            if rl: F.append('laid by a rule: is it on the photo?')
            x=[float(np.interp(s0,cu,GP[:,y])) for y in(0,1)]; kk=min(np.searchsorted(cu,s0,'right')-1,len(d)-1); un=d[kk]/l[kk]; O.append((i,{True:'ab',False:'ba',None:'both'}[ab],ln,round(s0,1),nm,round(sc,2),round(dx,2),use,to or '',round(x[0]-un[1]*z0,1),round(x[1]+un[0]*z0,1),'; '.join(F)))
for r in RW:
    if int(r[5])==0 : 
        if any(ab==(r[1]==0) for (i,ab) in FD if i==r[0]): O.append((r[0],'ab' if r[1]==0 else 'ba',r[2]&15,'','','','','','','','','read: no arrow here, but there is one'))
        continue
    g=''.join(z for z,b in(('l',1),('t',2),('r',4)) if int(r[5])&b); ln=r[2]&15; z=FD.get((r[0],None if ln==15 else r[1]==0),[])
    if not any(abs(q[0]-r[4])<4 and q[2]==g and q[1] in(ln,'middle') for q in z): O.append((r[0],'ab' if r[1]==0 else 'ba',ln if ln!=15 else 'middle',round(r[4],1),g,'','','','','','','not whole: cut or bent by the lane' if any(abs(q[0]-r[4])<4 for q in BAD.get((r[0],None if ln==15 else r[1]==0),[])) else 'missing'))
w=csv.writer(open(OUT,'w',encoding='utf-8',newline=''),delimiter='\t',lineterminator='\n'); w.writerow('piece direction lane_from_left s_from_a_m arrow fit beside_m lane_use photo_reading x z fault'.split()); w.writerows(O)
km=sum(c.L[i] for i in ids); print('%s: %d pieces (%.2f km), no lanes in the dump: %d pieces %s'%(ST[:60],len(ids),km/1000,len(noti),noti[:12])); A=[o for o in O if o[5]!='']; print('%d arrows found in the tiles, %d rows of the photo; the reading names the lane of %d arrows'%(len(A),sum(int(r[5])>0 for r in RW),sum(1 for o in A if o[8]))); print('faults:',dict(collections.Counter(f for o in O for f in o[11].split('; ') if f)))
for o in O:
    if o[11]: print(*o,sep=' | ')
