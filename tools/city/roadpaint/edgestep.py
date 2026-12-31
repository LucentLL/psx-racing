# edgestep.py PLAN CITY OUT.tsv [PIECES.txt] : RULE (the owner, 12-31, Tryon Street Sprint, slide 5): a lane begins with a taper or at a crossing, never at a curb or in grass. At every joint of two pieces of a main street that run on: how far the right pavement edge jumps (feet, + = outward), per direction of travel; and jumps inside a piece (over 5 ft within one knot, 10 m). Edges from the record's knots, where there are none the width of today's profile
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[1]); l=St.Lanes(A[0]); W=[]; at=collections.defaultdict(list); ONLY=set(map(int,open(A[3]).read().split())) if len(A)>3 else None
SH={'tw':(.3,.3),'ow':(.3,.3),'ra':(.6,1.8),'xw':(.9,2.4),'mw':(1.2,3.)}; PR=[('tw',2),('tw',3),('tw',4),('tw',5),('tw',6),('ow',1),('ow',2),('ow',3),('ow',4),('ra',1),('ra',2),('ra',3),('xw',2),('xw',3),('xw',4),('mw',2),('mw',3),('mw',4),('mw',5),('mw',6),('tw',7),('ow',5),('xw',5)]
main=lambda i:c.E[i]['cls'] in(2,3,4) and not c.E[i]['link'] and not c.E[i]['roundabout'] and len(c.P[i])>1
for e in c.E: at[e['a']].append(e['i']); at[e['b']].append(e['i'])
def half(i): r=l.r[i]; k,n=PR[(r[0] if r[1]==255 else r[1]) if r[0]<len(PR) else e['prof']]; s=SH[k]; return n*1.8288+s[0],n*1.8288+s[1]
def edge(i,node,out):   # right edge of the traffic that leaves the node over this piece (out) or arrives over it
    e=c.E[i]; P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; atA=e['a']==node; fwd=atA==out
    if e['oneway'] and not fwd: return None
    K=np.array(l.get(i,L)); hl,hr=half(i); q=K[:,2 if fwd else 1]; ok=np.isfinite(q); s=0. if atA else L
    kn=ok.any(); d=float(np.interp(s,K[ok,0],q[ok])) if kn and np.abs(K[ok,0]-s).min()<15 else (hr if fwd else hl); t=np.array(St.tan(P,min(max(s,.05),L-.05))); p=St.at(P,[s])[0]; sg=1 if fwd else -1; T=t*sg; N=np.array([T[1],-T[0]]); return p+N*d,T,N,kn,L
O=[]
for n in at:
    m=[i for i in at[n] if main(i)]
    if len(m)<2: continue
    for i in m:
        x=edge(i,n,False)
        if x is None: continue
        best=None
        for j in m:
            if j==i: continue
            y=edge(j,n,True)
            if y is None or x[1]@y[1]<.93: continue
            v=(c.E[j]['name']==c.E[i]['name'],float(x[1]@y[1]))
            if best is None or v>best[0]: best=(v,j,y)
        if best is None: continue
        _,j,y=best; d=float((y[0]-x[0])@(x[2]+y[2])/np.hypot(*(x[2]+y[2])))/.3048
        cr=any(k not in(i,j) and len(c.P[k])>1 and abs(float((lambda q:np.array(St.tan(q,.05 if c.E[k]['a']==n else St.cum(q)[-1]-.05)))(np.array(c.P[k],float)[:,:2])@x[1]))<.8 for k in at[n])
        if abs(d)>3 and (ONLY is None or i in ONLY or j in ONLY): O.append((round(d,1),'crossing' if cr else 'open street',i,j,n,round(float(c.N[n][0])),round(float(c.N[n][1])),c.E[i]['name'],round(x[4]),round(y[4]),'divided street begins or ends' if c.E[i]['oneway']!=c.E[j]['oneway'] else ''))
I=0
for i in range(len(c.E)):
    if not main(i) or not l.r[i][2]&1 or ONLY is not None and i not in ONLY: continue
    K=np.array(l.get(i,St.cum(np.array(c.P[i],float)[:,:2])[-1]))
    for col in((2,1) if not c.E[i]['oneway'] else (2,)):
        d=np.diff(K[:,col]); 
        for q in np.flatnonzero(np.abs(d)>1.524): I+=1; p=St.at(np.array(c.P[i],float)[:,:2],[(K[q,0]+K[q+1,0])/2])[0]; O.append((round(float(d[q])/.3048*(1 if col==2 else -1),1),'inside a piece',i,i,-1,round(float(p[0])),round(float(p[1])),c.E[i]['name'],round(c.E[i]['length']),0,''))
O.sort(key=lambda o:-abs(o[0])); f=open(A[2],'w',encoding='utf-8',newline='\n'); print('jump_ft\twhere\tfrom\tto\tnode\tx\tz\tname\tlength_m\tlength_next_m\tnote',file=f); [print(*o,sep='\t',file=f) for o in O]
for w in('open street','crossing','inside a piece'):
    v=[o[0] for o in O if o[1]==w]; print('%-15s a lane begins with a jump: over 3 ft %d, over 5 ft %d, over 9 ft %d | ends with a jump: over 5 ft %d, over 9 ft %d'%(w,sum(x>3 for x in v),sum(x>5 for x in v),sum(x>9 for x in v),sum(x<-5 for x in v),sum(x<-9 for x in v)))
