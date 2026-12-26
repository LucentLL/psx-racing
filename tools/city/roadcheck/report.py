"""report.py FOUND.tsv OUT.tsv [CITY.bytes]: the common fault list (PHYSICS + GROUND, PC145) from what roadcheck.exe found: street, edge, lane, race route; most kink first, holes on top.
Second file OUT_new.tsv: only what PC143 did not have there and what is worth a look (lane 5 cm, shoulder 7.6 cm, every hole, pit, loose island and chip in the road).
Lane numbers come from the street file's own lane count and offset (1 = leftmost in driving direction; two-way: 1 = beside the middle line), not from the photo lanes: near a junction they are a guide."""
import os; _H=os.path.dirname(os.path.abspath(__file__)); import sys,struct,math; sys.path[:0]=[os.path.join(_H,'..')]; import numpy as np,lanes_census as LC
SRC,OUT=sys.argv[1:3]; P=sys.argv[3] if len(sys.argv)>3 else os.path.join(_H,'../../../Assets/PSXRacing/Resources/charlotte_city.bytes')
N,E,_,DEG=LC.read_city(P); b=open(P,'rb').read(); _,ver,ns=struct.unpack_from('<Iii',b,0); S={}
for i in range(ns): t,o,l=struct.unpack_from('<4sii',b,12+12*i); S[t.decode()]=(o,l)
p=S['ROUT'][0]
def rs():
    global p; n=s=0
    while True:
        c=b[p]; p+=1; n|=(c&127)<<s; s+=7
        if not c&128: break
    t=b[p:p+n].decode(); p+=n; return t
nr,=struct.unpack_from('<i',b,p); p+=4; ON={}
for _ in range(nr):
    i,nm=rs(),rs(); p+=7+12; n,=struct.unpack_from('<i',b,p); p+=4
    for k in range(n): ON.setdefault(struct.unpack_from('<i',b,p)[0],set()).add(nm); p+=5
assert p==sum(S['ROUT']),'routes not read to the end'
# all segments in a grid of 64 m
A=[];B=[];EI=[]
for e in E:
    q=e['pts']; A+=q[:-1]; B+=q[1:]; EI+=[e['i']]*(len(q)-1)
A=np.array(A,float); B=np.array(B,float); EI=np.array(EI); G={}
for k in range(len(A)):
    for gx in range(int(min(A[k,0],B[k,0])//64),int(max(A[k,0],B[k,0])//64)+1):
        for gz in range(int(min(A[k,1],B[k,1])//64),int(max(A[k,1],B[k,1])//64)+1): G.setdefault((gx,gz),[]).append(k)
def near(x,z):
    c=sorted({k for dx in(-1,0,1) for dz in(-1,0,1) for k in G.get((int(x//64)+dx,int(z//64)+dz),())})
    if not c: return []
    a,v=A[c],B[c]-A[c]; w=np.array([x,z])-a; t=np.clip((w*v).sum(1)/np.maximum(1e-9,(v*v).sum(1)),0,1); d=w-v*t[:,None]; D=np.hypot(d[:,0],d[:,1]); L=np.maximum(1e-9,np.hypot(v[:,0],v[:,1])); off=(v[:,0]*w[:,1]-v[:,1]*w[:,0])/L; best={}
    for j in np.argsort(D):
        e=int(EI[c[j]])
        if e not in best: best[e]=(float(D[j]),float(off[j]))
        if len(best)>=8: break
    return [(d,o,e) for e,(d,o) in best.items()]
def where(x,z,kind,nb):
    cand=[]
    for d,o,e in nb:
        q=E[e]; pl,mi=q['plus'],q['minus']; inside=-mi-.3<=o<=pl+.3 and d<=max(pl,mi)+.5
        cand.append((0 if inside else 1,d,o,e))
    if not cand: return 'beside','-',-1
    f,d,o,e=min(cand); q=E[e]
    if f:
        nm=q['name']; both=[r for r in cand if nm and E[r[3]]['name']==nm and E[r[3]]['oneway']]
        return ('median' if len(both)>1 and both[0][1]+both[1][1]<30 and both[0][2]>0 and both[1][2]>0 else 'beside'),'-',e
    off=q['off']; W=LC.LANE; n=q['lanes'] if q['oneway'] else LC.PROFILES[q['prof']][2]
    if q['oneway']:
        k=int(math.floor((n*W/2+off-o)/W))+1; return ('lane',str(k),e) if 1<=k<=n else ('shoulder','-',e)
    k=int(abs(o-off)/W+(.5 if n%2 else 0))+(0 if n%2 else 1); m=n//2
    if n%2 and k==0: return 'lane','turn',e
    return ('lane',str(k),e) if k<=m else ('shoulder','-',e)
rows=[l.rstrip('\n').split('\t') for l in open(SRC,encoding='utf-8')][1:]; out=[]; new=[]; cnt={}
for r in rows:
    x,z=float(r[0]),float(r[1]); kind=r[3]; nb=near(x,z); wh,ln,e=where(x,z,kind,nb); race=sorted({n for d,o,q in nb if d<18 and q in ON for n in ON[q]}); kink=float(r[8]); was=r[7]
    row=[r[0],r[1],'-' if kind=='hole' else r[2],kind,'-' if kind=='hole' else r[4],r[5],r[6],wh,ln,E[e]['name'] or '(no name)' if e>=0 else '-',str(e),', '.join(race) or '-',was,'ground','','-' if kind=='hole' else r[8]]
    out.append((kind!='hole',-kink,row))
    if kind in('step','drop'): fresh=was=='-' or kink-float(was)>1; worth=kink>=(5 if kind=='step' and wh=='lane' else 7.6)
    elif kind=='hole': fresh=was=='-' or float(was[:-1])<50; worth=True
    else: fresh=was=='0'; worth=True
    if fresh and worth: new.append((kind!='hole',-kink,row)); cnt[kind]=cnt.get(kind,0)+1
H='x z y kind height_cm length_m width_m where lane street edge race pc143_cm source looked kink_cm'.split()
for f,L in((OUT,out),(OUT.replace('.tsv','')+'_new.tsv',new)):
    L.sort(key=lambda r:r[:2]); open(f,'w',encoding='utf-8',newline='\n').write('\n'.join('\t'.join(r) for r in [H]+[q[2] for q in L])+'\n')
print(len(out),'places;',len(new),'new against PC143 and worth a look:',', '.join('%s %d'%k for k in sorted(cnt.items())),'; on a race route',sum(r[2][11]!='-' for r in new))
