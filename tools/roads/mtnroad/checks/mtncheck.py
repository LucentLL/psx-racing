# mtncheck.py <wide.json> <dump.txt> [waypoints.npy] : the checks every laid mountain road goes through, on the built stage (dump of MtnBoxRun.DumpGround with PSX_MTN_ALL=1)
#  1 folded faces, 2 open edges round the piece, 3 the stage's ground through it, 4 side roads' mouths against it, 5 things standing on it, 6 paint off its surface, 7 rock patches in the verge, 8 the lap's line on it: height, room, bumps
import sys,json,numpy as np,shapely
from collections import defaultdict
import soup
from shapely.ops import unary_union
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); fails=0
def say(n,bad,txt): 
    global fails
    fails+=bool(bad); print(('FAIL ' if bad else 'ok   ')+n+': '+txt)
HARD=('asphalt','gutter','walk','concrete','gravel','sand'); LAND=('verge','floor','median')
OWN=[k for k in G if k[0].startswith('SideRoad_W')]; own=np.concatenate([G[k] for k in OWN]); own=own[soup.up(own)]; PN=[k for k in OWN if 'SidePaint' in k[1]]; surfk=[k for k in OWN if k not in PN]; S_=np.concatenate([G[k] for k in surfk]); fold=~soup.up(S_); S_=S_[~fold]; ST=soup.Top(S_)
T=[];K=[]
for p in d['parts']:
    if p['m'] in HARD+LAND: v=np.array(p['v'],float).reshape(-1,3); q=np.array(p['t']).reshape(-1,3); T.append(v[q]); K+=[p['m']]*len(q)
T=np.concatenate(T); K=np.array(K); hard=np.isin(K,HARD); wp=np.load(sys.argv[3]) if len(sys.argv)>3 else None
def lap(P):
    if wp is None: return ''
    i=np.hypot(*(wp[:,[0,2]]-np.asarray(P)).T).argmin(); return '%d m'%(4*i)
def areas(T): a=T[:,1]-T[:,0]; b=T[:,2]-T[:,0]; return np.linalg.norm(np.cross(a,b),axis=1)/2
cr=(T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2]); f=cr>1e-3; say('faces turned over',f.any(),'%d'%f.sum()+(' at '+', '.join(sorted({lap(x) for x in T[f].mean(1)[:,[0,2]]})[:8]) if f.any() else ''))
# 2 open edges: just outside the piece's rim, what lies there
OTH=[k for k in G if k not in OWN and k[0].startswith(('GroundN','SideRoad_','RoadEdge','Road','Kerb','Shoulder','Bank','Cut','Verge','Rock','Terrain','EndPad'))]; print('     other surfaces:',sorted({k[0].rstrip('0123456789_') for k in OTH})); OT=np.concatenate([G[k] for k in OTH]); OT=OT[soup.up(OT)]; OO=soup.Top(OT)
R3=np.round(T[:,:,[0,2]],2); cnt=defaultdict(int); at={}
for i in range(len(T)):
    for a in range(3): p,q=tuple(R3[i,a]),tuple(R3[i,(a+1)%3]); e=(min(p,q),max(p,q)); cnt[e]+=1; at[e]=(i,a)
E=[at[e] for e,n in cnt.items() if n==1]; P=[];O=[];LN=[]
for i,a in E:
    A,B,C=T[i,a][[0,2]],T[i,(a+1)%3][[0,2]],T[i,(a+2)%3][[0,2]]; L=np.hypot(*(B-A))
    if L<.02: continue
    n=np.array([(B-A)[1],-(B-A)[0]])/L; n=-n if n@(C-A)>0 else n; m=max(1,int(L/.5))
    for j in range(m): x=A+(B-A)*(j+.5)/m; P.append(x); O.append(n); LN.append(L/m)
P=np.array(P);O=np.array(O);LN=np.array(LN); yi,_=ST.at(P-O*.02); yo,_=OO.at(P+O*.03); ya,_=OO.at(P-O*.02); y2,_=OO.at(P+O*.30)
gap=yi-yo; op=(gap>.05)&(yi>ya+.0); hole=yo<-1e8; say('open edges',LN[op|hole].sum()>5,'%.0f m of %.0f stand more than 2 in over what lies beside them, %.0f m beside nothing at all'%(LN[op&~hole].sum(),LN.sum(),LN[hole].sum()))
W=defaultdict(lambda:[0,0.])
for x,l,g,h in zip(P,LN,gap,hole):
    if g>.05 or h: w=W[lap(x)]; w[0]+=l; w[1]=max(w[1],9.99 if h else g)
print('     '+', '.join('%s %.1f m %.0f in'%(k,a,b*39.4) for k,(a,b) in sorted(W.items(),key=lambda q:-q[1][0])[:14]))
# 3 the stage through the piece
c=T.mean(1); big=areas(T)>.02; pts=[c[big]]; w=np.array([[.6,.2,.2],[.2,.6,.2],[.2,.2,.6]]); pts+=[np.einsum('k,nkj->nj',q,T[big]) for q in w]; pts=np.concatenate(pts); kk=np.tile(K[big],4); ar=np.tile(areas(T[big])/4,4); ys,_=ST.at(pts[:,[0,2]]); yg,j=OO.at(pts[:,[0,2]]); nS=np.concatenate([[k[0].startswith('SideRoad_') and 'Edge' not in k[0]]*int(soup.up(G[k]).sum()) for k in OTH]); lapd=nS[np.maximum(j,0)]&(yg-ys<.03); up=(yg>ys+.004)&(yg-ys<6)&(ys>-1e8)&~lapd;      # a side road laps its mouth by a hair
h=up&np.isin(kk,HARD); say('stage through the pavement',ar[h].sum()>.5,'%.1f m2'%ar[h].sum()+(' at '+', '.join(sorted({lap(x) for x in pts[h][:,[0,2]]})[:10]) if h.any() else ''))
rim=np.isin(kk,LAND); print('     through the land beside: %.0f of %.0f m2 (its rim goes under on purpose)'%(ar[up&rim].sum(),ar[rim].sum()))
# 4 mouths
HU=unary_union([shapely.Polygon(t) for t in T[hard][:,:,[0,2]]]); shapely.prepare(HU)
for r in d['roads']:
    q=np.array(r['xz']).reshape(-1,2); y=np.array(r['y']); a=(q[1]-q[0])/np.hypot(*(q[1]-q[0])); n=np.array([a[1],-a[0]]); hw=r['w0']/2*.9; v=np.linspace(-hw,hw,9); B=q[0]+n*v[:,None]; ins=ST.at(B-a*.35)[0]; out=np.maximum(OO.at(B+a*.35)[0],ST.at(B+a*.35)[0]); g=out-ins; ok=(ins>-1e8)&(out>-1e8); m=np.abs(g[ok]).max() if ok.any() else 9; say('mouth of %s at %s'%(r['name'] or r['cls'],lap(q[0])),m>.10,'step over 28 in of way: most %.1f in, %d of 9 places there'%(m*39.4,ok.sum()))
# 4b the laid land over a side road
SO=[k for k in OTH if k[0].startswith('SideRoad_') and 'Edge' not in k[0]]
if SO:
    q=np.concatenate([G[k] for k in SO]); SR_=soup.Top(q[soup.up(q)])
    for r in d['roads']:
        q=np.array(r['xz']).reshape(-1,2); c=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); s=np.arange(1.,min(c[-1]-7,45.),.5); C=np.stack([np.interp(s,c,q[:,k]) for k in (0,1)],1); a=np.gradient(C,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; n=np.stack([a[:,1],-a[:,0]],1); v=np.linspace(-.42,.42,7)*r['w']; P=(C[:,None]+n[:,None]*v[None,:,None]).reshape(-1,2); o=ST.at(P)[0]; me=SR_.at(P)[0]; g=OO.at(P)[0]; b=((o>me+.005)|(g>me+.03))&~shapely.contains_xy(HU,P[:,0],P[:,1]); say('side road %s at %s uncovered'%(r['name'] or r['cls'],lap(q[0])),b.mean()>.005,'%.1f %% of its first %.0f m under land%s'%(b.mean()*100,s[-1],(" at (metres out, metres right) "+str([(round(float(s[z//7]),1),round(float(v[z%7]),1),"laid" if o[z]>me[z]+.005 else "ground",round(float((max(o[z],g[z])-me[z])*39.4),1)) for z in np.nonzero(b)[0][:6]])) if b.any() else ""))
# 5 things on the pavement
HP=unary_union([shapely.Polygon(t) for t in T[hard][:,:,[0,2]]]).buffer(-.15); shapely.prepare(HP); st=defaultdict(int); wh={}
for (n,m),t in G.items():
    if (n,m) in OWN or (n,m) in OTH or n.startswith(('Wide','Paint','Line','Collider')): continue
    b=t.reshape(-1,3); y,_=ST.at(b[:,[0,2]]) if len(b)<200000 else (np.full(len(b),-1e9),0); i=shapely.contains_xy(HP,b[:,0],b[:,2])&(b[:,1]<y+4.5)&(b[:,1]>y+.03)
    if i.any(): st[n]+=int(i.sum()); wh[n]=lap(b[i][0][[0,2]])
say('things standing on it',st,'none' if not st else ', '.join(f'{n} ({c} corners, {wh[n]})' for n,c in sorted(st.items(),key=lambda q:-q[1])[:12]))
# 6 paint
q=np.concatenate([G[k] for k in PN]) if PN else np.zeros((0,3,3)); c=q.mean(1); y,_=ST.at(c[:,[0,2]]); h=c[:,1]-y; b=(h<.004)|(h>.06); say('paint on its surface',b.sum()>5,'%d of %d faces under it or in the air (least %.1f mm, most %.1f)'%(b.sum(),len(q),h.min()*1000 if len(h) else 0,h.max()*1000 if len(h) else 0)+(' at '+', '.join(sorted({lap(x) for x in c[b][:,[0,2]]})[:8]) if b.any() else ''))
# 7 rock patches
land=[k for k in surfk if 'Bank' in k[1] or 'Rock' in k[1] or 'Cut' in k[1]]
if land:
    R=np.concatenate([G[k] for k in land]); R=R[soup.up(R)]; u=unary_union([shapely.Polygon(t).buffer(.02) for t in R[:,:,[0,2]]]); HB=HP.buffer(.15); iso=[g for g in getattr(u,'geoms',[u]) if .5<g.area<15 and g.distance(HB)<8]; print('     rock on the land: %.0f m2 in %d places, %d small ones within 26 ft of the pavement: '%(u.area,len(getattr(u,'geoms',[u])),len(iso))+', '.join('%s %.0f m2'%(lap(np.array(g.centroid.coords[0])),g.area) for g in iso[:12]))
# 8 the lap's line
if wp is not None:
    i0,i1=int(d['from']/4),int(d['to']/4); W=wp[i0:i1+1]; s=np.arange(0,(i1-i0)+.01,.125); X=np.stack([np.interp(s,np.arange(len(W)),W[:,k]) for k in range(3)],1); y,_=ST.at(X[:,[0,2]]); ok=y>-1e8; e=y-X[:,1]-.12; say('height on the lap line',np.abs(e[ok]).max()>.25 or (~ok[4:-4]).any(),'off the lap by %.2f m in the middle, %.2f most (%d m), %d of %d places not on it'%(np.median(np.abs(e[ok])),np.abs(e[ok]).max(),4*(i0+s[ok][np.abs(e[ok]).argmax()]),(~ok).sum(),len(s)))
    z=np.interp(s,s[ok],y[ok]); g=np.diff(z)/.5; k=np.abs(np.diff(g)); print('     sharpest change of grade over 1.6 ft: %.1f %% at %d m; steepest grade %.1f %%'%(k.max()*100,4*(i0+s[1:-1][k.argmax()]),np.abs(g).max()*100)); say('bumps',k.max()>.04,'%d places over 4 %%'%(k>.04).sum())
    r=np.minimum(d['wl'],d['wr']); say('room of the race',r.min()<2.3,'least %.1f m to a side'%r.min())
print('CHECKS '+('PASSED' if not fails else f'{fails} FAILED'))
