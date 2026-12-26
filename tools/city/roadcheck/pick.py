"""pick.py OUT.txt [EXTRA_LIST.txt ..] [CITY.bytes]: the tiles to bake offline and check BEFORE a whole bake:
 1. every tile within 24 m of a race route's streets; 2. every tile with a node where a divided road joins one undivided road or changes its pieces (the rounded median ends);
 3. one tile in 60 of all others with a street (always the same ones); 4. the tiles of the extra lists (what the new data touches)."""
import os; _H=os.path.dirname(os.path.abspath(__file__)); import sys,struct; sys.path[:0]=[os.path.join(_H,'..')]; import lanes_census as LC
a=sys.argv[1:]; OUT=a[0]; P=next((q for q in a[1:] if q.endswith('.bytes')),os.path.join(_H,'../../../Assets/PSXRacing/Resources/charlotte_city.bytes')); X=[q for q in a[1:] if not q.endswith('.bytes')]
N,E,_,DEG=LC.read_city(P); b=open(P,'rb').read(); _,ver,ns=struct.unpack_from('<Iii',b,0); S={}
for i in range(ns): t,o,l=struct.unpack_from('<4sii',b,12+12*i); S[t.decode()]=(o,l)
p=S['ROUT'][0]
def rs():
    global p; n=s=0
    while True:
        c=b[p]; p+=1; n|=(c&127)<<s; s+=7
        if not c&128: break
    t=b[p:p+n]; p+=n; return t
nr,=struct.unpack_from('<i',b,p); p+=4; ON=set()
for _ in range(nr):
    rs(); rs(); p+=7+12; n,=struct.unpack_from('<i',b,p); p+=4
    for k in range(n): ON.add(struct.unpack_from('<i',b,p)[0]); p+=5
def cover(e,m):
    T=set()
    for (x0,z0),(x1,z1) in zip(e['pts'],e['pts'][1:]):
        L=max(1,int(((x1-x0)**2+(z1-z0)**2)**.5//16)+1)
        for k in range(L+1):
            x,z=x0+(x1-x0)*k/L,z0+(z1-z0)*k/L
            for dx in(-m,m):
                for dz in(-m,m): T.add((int((x+dx)//256),int((z+dz)//256)))
    return T
race=set(); every=set(); at={}
for e in E:
    c=cover(e,24); every|=c
    if e['i'] in ON: race|=c
    for n in(e['a'],e['b']): at.setdefault(n,[]).append(e)
split=set()
for n,l in at.items():
    one=[e for e in l if e['oneway'] and not e['link'] and not e['turn'] and e['cls']<=5]; 
    if len(one)==2 and len(l)==3 and one[0]['name']==one[1]['name'] and (one[0]['a']==n)!=(one[1]['a']==n):
        q=(l[0]['pts'][0] if l[0]['a']==n else l[0]['pts'][-1]); split.add((int(q[0]//256),int(q[1]//256)))
rest=sorted(every-race-split)[::60]; ex=set()
for f in X: ex|={tuple(map(int,l.replace(',',' ').split()[:2])) for l in open(f) if l.strip() and l.strip()[0] in '-0123456789'}
T=sorted(race|split|set(rest)|ex); open(OUT,'w').write('\n'.join('%d,%d'%t for t in T)+'\n')
print('race routes %d, median ends %d, sample %d of %d, extra %d: %d tiles'%(len(race),len(split),len(rest),len(every),len(ex),len(T)))
