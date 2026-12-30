# plsee.py LINES.tsv OUT.jpg N SEED [piece,piece] : N places drawn at random from the sure rows: photo strip 26 m long, left half bare, the read lines only as ticks at both ends (cyan = lines, yellow = yellow)
import sys,os,csv,random; TB,OUT,N,SD=sys.argv[1:5]; ONLY=sys.argv[5].split(',') if len(sys.argv)>5 else None; sys.argv=['x']; import streetnum as S,mos,numpy as np
from street import at,tan
from PIL import Image,ImageDraw; from scipy.ndimage import map_coordinates
c=S.city(); T=[r for r in csv.DictReader(open(TB,encoding='utf-8'),delimiter='\t')]; G={}
for r in T: G.setdefault((int(r['edge']),float(r['s_from_a_m'])),[]).append(r)
WH=os.environ.get('WHERE'); K=[k for k,v in G.items() if any(r['sure']=='1' for r in v) and (not ONLY or str(k[0]) in ONLY)]; random.Random(int(SD)).shuffle(K); K=K[:int(N)]
if WH: K=[(int(w.split(':')[0]),min((abs(k[1]-float(w.split(':')[1])),k[1]) for k in G if k[0]==int(w.split(':')[0]))[1]) for w in WH.split()]
k=16.; O=[]; CK=os.environ.get('CHECK'); GL={}
if CK:   # CHECK=<OUT.tsv of linecheck.py>: the other side's lane lines as red ticks
    for r in csv.DictReader(open(CK,encoding='utf-8'),delimiter='\t'): GL.setdefault((int(r['edge']),float(r['s'])),[]).extend([float(z) for z in r['dump'].split()] if r['dump'][:2]!='no' else [])
for i,s0 in K:
    L=c.L[i]; a,b=max(0,s0-13),min(L,s0+13); st=np.arange(a,b,1/k); q=np.array(at(c.P[i],st)); g=np.arange(a,b+1,2.); t=np.array([tan(c.P[i],min(z,L)) for z in g]); t=np.c_[np.interp(st,g,t[:,0]),np.interp(st,g,t[:,1])]; t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]
    v=np.arange(11,-11,-1/k); X=q[None,:,0]+v[:,None]*n[None,:,0]; Z=q[None,:,1]+v[:,None]*n[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; H=int(M*k); ph=np.array(mos.pmos(m[0],m[1],M,H)[0]).astype(float)
    A=np.stack([map_coordinates(ph[...,z],[((m[1]+M/2)-Z)*H/M,(X-(m[0]-M/2))*H/M],order=1) for z in range(3)],-1); I=Image.new('RGB',(430,X.shape[0]+16)); I.paste(Image.fromarray((255*(A.clip(0,255)/255)**.65).astype('u1')),(7,16)); d=ImageDraw.Draw(I); d.text((8,2),'%d at %.0f %s %s'%(i,s0,G[i,s0][0].get('number_from','')[:1]+G[i,s0][0].get('edges_from','')[:1],' / '.join(r['direction']+' '+r['lines_between_lanes_m']+(' ?'+r.get('why_not','') if r['sure']!='1' else '') for r in G[i,s0])),fill=(255,255,255)); w=7+X.shape[1]
    for r in G[i,s0]:
        for col,f in(('lines_between_lanes_m',(0,255,255)),('yellow_m',(255,220,0))):
            if r[col]=='-': continue
            for z in map(float,r[col].split()): y=16+(11-z)*k; d.line((0,y,16,y),fill=f,width=2); d.line((w-9,y,w+7,y),fill=f,width=2); x=7+(s0-a)*k; d.line((x-7,y,x+7,y),fill=f,width=1)
    for z in GL.get((i,s0),[]): y=16+(11-z)*k; x=7+(s0-a)*k; d.line((x-60,y,x-20,y),fill=(255,40,40),width=2)
    O.append(I)
W=int(os.environ.get('COLS','4')); hh=O[0].height+6; P=Image.new('RGB',(W*436,((len(O)+W-1)//W)*hh),(90,90,90))
for j,I in enumerate(O): P.paste(I,((j%W)*436,(j//W)*hh))
P.save(OUT,quality=90); print(P.size)
