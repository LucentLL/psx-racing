# joints2.py WAYS PLAN "STREET" OUT [answers..] : EVERY plain joint of a street (two pieces meet, no crossing road), each direction of travel by itself, judged from the reading on both sides.
# Lanes that go straight on, on the last read meters before the joint and the first after it (a crossing between them is looked through, turn lanes then end there by right). A lane is broken off when the car lanes that really go on (next lane within 1.8 m beside) are fewer.
# First line: how many joints were judged. Stops when a piece is missing in the dump.
import sys,csv,collections,itertools; WY,PL,ST,OUT=sys.argv[1:5]; AN=sys.argv[5:]; sys.argv=['x']; import streetnum as S,isl,numpy as np
c=S.city(); ids=[e['i'] for e in c.E if e['name']==ST and not e['link']]; C=S.cars(c,ids,WY,PL); ND=collections.defaultdict(list)
for e in c.E: ND[e['a']].append((e['i'],0)); ND[e['b']].append((e['i'],1))
near=set(ids)
for n in {x for i in ids for x in(c.E[i]['a'],c.E[i]['b'])}:
    if len(ND[n])==2: near|={i for i,_ in ND[n]}
A=S.mine(c,list(near)); LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in near: LN[k[0],k[1]>0].append(np.array(P,float))
h=lambda a,b:float(np.hypot(a[0]-b[0],a[1]-b[1]))
def seq(i,end,arr):   # reading of piece i for the traffic that arrives at (arr) or leaves its end `end`, from the joint outward
    f=(end==1)==arr; v=[z[0] if f else z[1] for z in A[i]]; g=[z[2] for z in A[i]]; return (v[::-1],g[::-1]) if end==1 else (v,g)
def reach(i,end,arr,depth=0):   # first read lanes from the joint outward; through a crossing and on into the next piece of the same street if this one is all crossing
    v,g=seq(i,end,arr); x=0
    for k,(z,q) in enumerate(zip(v,g)):
        if z=='X': x+=1; continue
        if z is None:
            if k<4: continue
            return None,'not read',x
        return z,q,x
    if depth<4:
        o=c.E[i]['a'] if end==1 else c.E[i]['b']; nx=[(j,y) for j,y in ND[o] if j!=i and c.E[j]['name']==c.E[i]['name'] and not c.E[j]['link']]
        nx=[(j,y) for j,y in nx if not c.E[j]['oneway'] or (y==1)==arr]
        if len(nx)==1 and nx[0][0] in A:
            z,q,y=reach(nx[0][0],nx[0][1],arr,depth+1); return z,q,x+y+1
    return None,'all crossing',x
def ends(i,end,arr):
    f=(end==1)==arr; nd=c.N[c.E[i]['b' if end else 'a']]; o=[]
    for P in LN.get((i,f),[]):
        P=P if h(P[0],c.P[i][0])+h(P[-1],c.P[i][-1])<=h(P[0],c.P[i][-1])+h(P[-1],c.P[i][0]) else P[::-1]; Z=P if end==1 else P[::-1]
        if h(Z[-1],nd)>13: continue
        t=Z[-1]-Z[max(-4,-len(Z))]; t=t/max(1e-6,np.hypot(*t)); o.append((Z[-1],t if arr else -t))
    # a lane that closed or opens a few meters off the joint does not reach it: along the road at most 4 m behind the lane that comes nearest
    if o:
        T=sum(t for _,t in o); T=T/max(1e-6,np.hypot(*T)); q=[float((p-np.array(nd,float))@T)*(-1 if arr else 1) for p,_ in o]; o=[z for z,w in zip(o,q) if w<=min(q)+4]
    return o
def pair(P,Q):   # lanes from left to right on both sides, paired in order; the shift that lets the most lanes meet, then the smallest steps
    if not P or not Q: return 0,0.
    t=sum(t for _,t in P); t=t/max(1e-6,np.hypot(*t)); f=lambda p:float(p[0]*t[1]-p[1]*t[0]); a=sorted(f(p) for p,_ in P); b=sorted(f(p) for p,_ in Q); m=min(len(a),len(b)); best=None
    for x in itertools.combinations(range(len(a)),m):
        for y in itertools.combinations(range(len(b)),m):
            d=[abs(a[i]-b[j]) for i,j in zip(x,y)]; k=(-sum(z<=1.8 for z in d),sum(d),max(d))
            if best is None or k<best: best=k
    return -best[0],best[2]
K=collections.Counter(); o=[]
for n,E in ND.items():
    if len(E)!=2 or E[0][0]==E[1][0] or not any(i in ids for i,_ in E): continue
    for (i,x),(j,y) in (E,E[::-1]):
        if c.E[i]['oneway'] and x==0 or c.E[j]['oneway'] and y==1: continue
        P,Q=ends(i,x,True),ends(j,y,False)
        if not P and not Q: K['no car lanes']+=1; continue
        K['all']+=1; a,ga,xa=reach(i,x,True); b,gb,xb=reach(j,y,False)
        go,step=pair(P,Q)
        cars=min(len(P),len(Q)); en=len(P)-len(Q)
        if a is None or b is None: st='NOT JUDGED: '+(ga if a is None else gb); need=None
        else:
            X=xa+xb>2; na=a[1] if X else sum(a); nb=sum(b); need=min(na,nb); K['judged']+=1; st='ok'
            if cars<need and len(P)>len(Q): st='LANE ENDS DEAD'; K['dead']+=1
            elif cars<need: st='lane begins only at the joint'; K['late']+=1
            elif go<need: st='lanes side by side do not meet'; K['sideways']+=1
        word=''
        if en>0:
            K['fewer lanes after']+=1
            if a is None or b is None: word='?'
            else: word='ends there really' if (sum(a)-sum(b)>=en or (xa+xb>2 and a[0]+a[2]>=en)) else 'fault'; K[word]+=1
        o.append((st,word,c.E[i]['name'],n,i,j,len(P),len(Q),go,need,S.T3(a),S.T3(b),'crossing' if xa+xb>2 else '',(ga+gb),round(step,1),*np.round(c.N[n])))
print('%s: judged %d of %d joints (each direction by itself); %d pieces, all in the lane dump'%(ST,K['judged'],K['all'],len(ids)))
print('lane that ends dead although the road has it further on: %d | lane that the photo already has before the joint, the cars only from the joint: %d | lanes there but more than 1.8 m beside each other: %d'%(K['dead'],K['late'],K['sideways'])); print('fewer lanes after than before: %d, of these %d end there really, %d are a fault'%(K['fewer lanes after'],K['ends there really'],K['fault']))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('state','fewer lanes after','street','node','from','to','car lanes before','after','that meet','needed (photo)','photo before (left through right)','photo after','between','sure','largest step m','x','z')]+sorted(o))
for r in sorted(o):
    if r[0]!='ok' or r[1] in('fault','?'): print(*r[:3],*r[3:])
