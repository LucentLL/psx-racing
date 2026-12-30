# splitchk.py WAYS PLAN "STREET" OUT : the places joints2.py leaves out: nodes with more than two pieces (the road divides or closes, a side street, a crossing). Each direction by itself: do the car lanes that go straight on meet a lane behind the node, within 1.8 m sideways?
# (12-29: 20558 lay one whole lane too far left beside 20559, where Eastway divides; joints2 does not judge such nodes and crossthru only counts.) Lanes on both sides are carried on straight to the middle of the gap between them; gaps over 25 m are named, not judged.
import sys,re,itertools,dumpin; AV=sys.argv[:]; WY,PL,ST,OUT=AV[1:5]; WY=dumpin.ways(WY); src=open('crossthru.py').read(); sys.argv=['x',WY,PL,ST,OUT]; exec(src[:src.index("K=collections.Counter(); o=[]")])
import isl,numpy as np; near=I; j2=open('joints2.py').read(); LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in I: LN[k[0],k[1]>0].append(np.array(P,float))
h=lambda a,b:float(np.hypot(a[0]-b[0],a[1]-b[1])); exec(j2[j2.index("def ends("):j2.index("def pair(")])
def meet(P,Q):   # P arriving, Q leaving: [(point, heading)] ; both carried to the middle of the gap; sideways positions from left to right
    tp=sum(t for _,t in P); tp=tp/np.hypot(*tp); tq=sum(t for _,t in Q); tq=tq/np.hypot(*tq); t=tp+tq; t=t/np.hypot(*t); al=lambda p:float(p@t); gap=min(al(q) for q,_ in Q)-max(al(p) for p,_ in P); m=(min(al(q) for q,_ in Q)+max(al(p) for p,_ in P))/2; la=lambda p:float(p[0]*t[1]-p[1]*t[0])
    a=sorted(la(p+u*((m-al(p))/max(.5,float(u@t)))) for p,u in P); b=sorted(la(p+u*((m-al(p))/max(.5,float(u@t)))) for p,u in Q); return gap,a,b
K=collections.Counter(); o=[]; seen=set()
for n,E in ND.items():
    if len(E)<=2: continue
    for i,x in E:
        if i not in I or c.E[i]['oneway'] and x==0: continue
        k=on(i,x,False)
        if not k: continue
        j,y=k; P,Q=ends(i,x,True),ends(j,y,False); f1=(x==1); K['all']+=1
        if not P or not Q: K['no lanes at the node']+=1; o.append(('no lanes at the node',n,i,j,len(P),len(Q),'','','',*[round(v) for v in c.N[n]])); continue
        a,ga,_,_=rd(i,x,True); b,gb,_,_=rd(j,y,False); gap,p,q=meet(P,Q); q6=r[i]; v=c.S if False else None
        ma=0 if not q6 or not q6[2]&8 else bin(q6[6] if f1 else q6[7]).count('1'); al=len({c.E[z]['name'] for z,_ in E})>1
        if gap>25: K['gap over 25 m']+=1; o.append(('gap %.0f m, not judged'%gap,n,i,j,len(p),len(q),'','','',*[round(v) for v in c.N[n]])); continue
        K['judged']+=1; best=None; m=min(len(p),len(q))
        for X in itertools.combinations(range(len(p)),m):
            for Y in itertools.combinations(range(len(q)),m):
                d=[abs(p[u]-q[w]) for u,w in zip(X,Y)]; z=(-sum(e<=1.8 for e in d),sum(d),max(e for e in d)); best=z if best is None or z<best else best
        need=min(len(p)-(ma if al else 0),len(q)); hit=-best[0]; st='ok' if hit>=need else 'FAULT: %d lanes should go on, %d meet'%(need,hit)
        if al and ma and hit<len(p)-ma: pass
        K['fault']+=st!='ok'; o.append((st,n,i,j,len(p),len(q),ma,' '.join('%+.1f'%(z-p[0]) for z in p),' '.join('%+.1f'%(z-p[0]) for z in q),*[round(v) for v in c.N[n]]))
print('%s: %d places with more than two pieces, judged %d, %s'%(ST,K['all'],K['judged'],', '.join('%s %d'%(k,v) for k,v in K.items() if k not in('all','judged'))))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('state','node','from','to','lanes before','behind','only turning before','before, m from the leftmost','behind','x','z')]+sorted(o,key=str))
for q in sorted(o,key=str):
    if q[0]!='ok': print(*q,sep=' | ')
