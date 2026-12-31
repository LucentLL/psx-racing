# uc/harol.py SET_IN SET_OUT DATA : the crossing Harris at the shopping center's divided drive (nodes 3462 + 3497) as one outline: today's asphalt edge where it fits, the photo's curb at the drive's mouth, at the link road's northwest corner and at the two planted noses. Also the curb of Harris inbound along the right-turn lane into the drive (rows of piece 2263).
import sys,os,json,shutil,struct,pickle,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import olblock as O,streetfile as F
from streetfile import cum,at; from shapely.geometry import Polygon,LineString,Point; from olsplit import split
S,D,DT=sys.argv[1:4]; k=F.Kit(DT); h,B,rest=O.read(S+'/charlotte_outlines.bytes'); AS=pickle.load(open('uc/har_as.pkl','rb')); px=lambda u,v:(6922+u/14.,12212-v/14.)
def fr(e,s): p=at(k.P[e],s); u=at(k.P[e],min(s+1,k.L(e)))-at(k.P[e],max(s-1,0)); u/=np.hypot(*u); return p,np.array([-u[1],u[0]])
P=lambda e,s,l:tuple(float(x) for x in fr(e,s)[0]+fr(e,s)[1]*l)   # l = m left of travel
# arm: piece, leaves here?, place along it (m), left and right of travel (m), open to the next arm (no curb)
AR=[(25626,1,37.,7.3,5.1,0),(2264,1,26.,3.2,6.19,0),(2286,0,121.,2.13,2.18,1),(9395,0,121.,5.95,7.62,0),(25587,0,405.,6.62,9.85,0),(15300,1,31.,6.08,7.61,0),(2290,0,87.,2.13,2.18,1),(2263,0,86.,3.16,8.73,0)]
def smooth(q,r=.8,n=3):
    q=np.array(q,float)
    for _ in range(n): a=.75*q[:-1]+.25*q[1:]; b=.25*q[:-1]+.75*q[1:]; q=np.vstack([q[:1],np.stack([a,b],1).reshape(-1,2)[1:-1],q[-1:]])
    return [tuple(v) for v in np.array(LineString(q).simplify(.03).coords)]
def tile(a,b):   # today's drawn edge between two places, the short way
    G=max(getattr(AS,'geoms',[AS]),key=lambda g:g.area); L=min([G.exterior,*G.interiors],key=lambda r:r.distance(Point(a))+r.distance(Point(b))); s,t=L.project(Point(a)),L.project(Point(b)); C=np.array(L.coords); c=cum(C); n=c[-1]; w=[(t-s)%n,(s-t)%n]; g=1 if w[0]<w[1] else -1; x=[s+g*q for q in np.arange(0,min(w),.5)]+[t]; return [tuple(L.interpolate(v%n).coords[0]) for v in x]
X=[]
for e,fa,s,l,r,op in AR:
    L_,R_=(P(e,s,l),P(e,s,-r)) if fa else (P(e,s,-r),P(e,s,l)); X.append([e,fa,s,R_,L_,op])
# between the arms, from one's left corner to the next one's right corner (seen from the crossing)
nw=[px(330,620),px(352,650),px(378,690),px(400,740),px(408,800),px(400,860),px(375,905)]
def dn(q): return smooth(q)
def soft(q,sg=3.):   # a chain of two sources: evened out over about 10 ft, both ends held
    from scipy.ndimage import gaussian_filter1d
    L=LineString(q); n=int(L.length/.5); v=np.array([L.interpolate(i/n,normalized=True).coords[0] for i in range(n+1)]); w=2*v[0]-v[1:13][::-1]; z=2*v[-1]-v[-13:-1][::-1]; o=gaussian_filter1d(np.vstack([w,v,z]),sg,axis=0)[12:-12]; o[0],o[-1]=v[0],v[-1]; return [tuple(x) for x in np.array(LineString(o).simplify(.03).coords)]
CH={0:dn([X[0][4],(6997.0,12197.3),(6994.1,12194.0),(6991.7,12190.2),(6988.3,12187.7),(6983.9,12186.8),(6979.1,12187.2),(6974.7,12188.6),X[1][3]]),
 1:dn([X[1][4],P(2264,21,3.6),(6968.9,12179.6),(6969.7,12177.6),(6969.0,12175.4),(6967.2,12174.9),P(2286,138,2.13),P(2286,130,2.13),X[2][3]]),
 2:[X[2][4],X[3][3]],
 3:soft([X[3][4]]+tile(X[3][4],nw[0])[1:-5]+dn(nw)[2:-2]+tile(nw[-1],X[4][3])[6:]),
 4:[X[4][4]]+tile(X[4][4],X[5][3])[1:-1]+[X[5][3]],
 5:dn([X[5][4],(6989.9,12147.6),(6985.2,12152.2),(6982.8,12154.6),(6983.0,12156.6),(6985.4,12156.8),(6988.0,12155.4),P(2290,92,2.13),X[6][3]]),
 6:[X[6][4],X[7][3]],
 7:dn([X[7][4],(7003.0,12166.6),(7000.8,12170.5),(6999.6,12174.9),(6999.5,12178.7),(7000.2,12182.1),(7001.9,12184.5),(7007.9,12191.7),X[0][3]])}
ring=[]
for i in range(8):
    ring.append(X[i][3]); c=CH[i]; ring+=[X[i][4]]+[tuple(map(float,q)) for q in c[1:-1]]
r2=[ring[0]]; key={tuple(np.round(q,3)) for x in X for q in(x[3],x[4])}
for q in ring[1:]:
    if np.hypot(q[0]-r2[-1][0],q[1]-r2[-1][1])<.12 and tuple(np.round(q,3)) not in key: continue
    r2.append(q)
G=Polygon(r2); print('ring',len(r2),'valid',G.is_valid,'ccw',G.exterior.is_ccw,'%.0f sq m'%G.area); json.dump([[(60,255,60),[list(q) for q in r2+r2[:1]]],*[[(255,40,40),[list(x[3]),list(x[4])]] for x in X]],open('uc/har_new.json','w')); assert G.is_valid and G.exterior.is_ccw
g=tuple(k.N[3462][:2]); arms=[]
for e,fa,s,R_,L_,op in X: q=at(k.P[e],s); arms.append([e,fa,float(s if fa else k.L(e)-s),R_,L_,op,(float(q[0]),float(q[1]))])
b=dict(own=3462,org=g,members=[3462,3497],inside=[],arms=arms,ring=r2,flag=[0]*len(r2),holes=[]); assert not any({3462,3497}&set(x['members']) for x in B)
JS=json.load(open(S+'/outlines145.json')); rd=lambda q:[round(float(q[0]),2),round(float(q[1]),2)]; B.append(b); JS.append(dict(junction=3462,members=[3462,3497],inside=[],rows=[dict(piece=e,end='a' if fa else 'b',s=round(s,2),left=rd(L_),right=rd(R_)) for e,fa,s,R_,L_,op in X],outline=[rd(q) for q in r2],mouths=[],holes=[]))
# curb rows: the right curb of 2263 along the turn lane, off the photo
C=split(open(S+'/charlotte_outlines.bytes','rb').read())[2]; C={e:[tuple(map(float,q)) for q in r] for e,r in C.items()}; assert 2263 not in C
ph=np.array([(4,7.1),(10,7.6),(16,8.6),(22,9.4),(30,9.5),(47,9.25),(62,9.2),(78,8.75),(86,8.73),(90,9.0)]); s=np.arange(6,90.1,2.); C[2263]=[(float(x),0.,float(np.interp(x,ph[:,0],ph[:,1])),0.,float(np.clip((x-6)/10,0,1))) for x in s]
# 2264 begins at the crossing: today's rows stay behind the row
os.makedirs(D,exist_ok=True); [shutil.copy(S+'/'+f,D) for f in os.listdir(S) if os.path.isfile(S+'/'+f)]; I=rest.rfind(b'CURB'); assert I==0
nr=b'CURB'+struct.pack('<i',len(C))+b''.join(struct.pack('<ii',e,len(C[e]))+b''.join(struct.pack('<5f',*q) for q in C[e]) for e in C)
O.write(D+'/charlotte_outlines.bytes',h,B,nr,len(k.E),len(k.N)); json.dump(JS,open(D+'/outlines145.json','w')); hh,B2,r3=O.read(D+'/charlotte_outlines.bytes'); print('outlines',len(B2),struct.unpack_from('<iii',hh,4),'curb rows on',len(split(open(D+'/charlotte_outlines.bytes','rb').read())[2]),'streets')
