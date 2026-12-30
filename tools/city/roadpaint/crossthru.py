# crossthru.py WAYS PLAN "STREET" OUT : every crossing on a street, each direction: lanes that go straight on before it (all lanes less the ones that may only turn) against the lanes behind it. More before than behind = a straight lane ends at the crossing.
# Both for the reading and for the finished plan. First line: how many were judged.
import sys,csv,collections,math; WY,PL,ST,OUT=sys.argv[1:5]; sys.argv=['x']; import streetnum as S
from street import Lanes
c=S.city(); ids=[e['i'] for e in c.E if e['name']==ST and not e['link']]; I=set(ids); C=S.cars(c,ids,WY,PL); A=S.mine(c,ids); r=Lanes(PL).r; ND=collections.defaultdict(list)
for e in c.E: ND[e['a']].append((e['i'],0)); ND[e['b']].append((e['i'],1))
def dirn(i,end):   # heading of travel away from the node
    P=c.P[i] if end==0 else c.P[i][::-1]; q=P[min(len(P)-1,3)]; return math.atan2(q[1]-P[0][1],q[0]-P[0][0])
def on(i,end,arr):   # straight on from piece i over its end `end`: the street's next piece and the end it begins with
    n=c.E[i]['b' if end else 'a']; h=dirn(i,end)+math.pi; best=None
    for j,y in ND[n]:
        if j==i or j not in I or (c.E[j]['oneway'] and (y==1)!=arr): continue
        d=abs((dirn(j,y)-h+math.pi)%(2*math.pi)-math.pi)
        if d<.9 and (best is None or d<best[0]): best=(d,j,y)
    return best and best[1:]
def rd(i,end,arr,depth=0):   # first reading from this end inward, through pieces that lie wholly in the crossing: (lanes, sure, piece, its end)
    f=(end==1)==arr; v=[(z[0] if f else z[1],z[2]) for z in A[i]]; v=v[::-1] if end==1 else v
    for z,q in v:
        if z is not None and z!='X': return z,q,i,end
    k=on(i,1-end,arr) if depth<5 else None
    return rd(k[0],k[1],arr,depth+1) if k else (None,'-',i,end)
def cr(i,end,arr):   # lanes of the cars 6 m off the end (off the crossing), and how many of them may only turn (None = the plan has no lane set there, the map's own holds)
    f=(end==1)==arr; v=[z[0] if f else z[1] for z in C[i]]; v=v[::-1] if end==1 else v; n=v[min(6,len(v)-1)]; q=r[i]; m=None if not q or not q[2]&8 else bin(q[6] if f else q[7]).count('1'); return n,m
K=collections.Counter(); o=[]
seen=set()
for n,E in ND.items():
    for i,x in E:
        if i not in I or c.E[i]['oneway'] and x==0: continue
        k=on(i,x,False)
        if not k: continue
        j,y=k; al=len(E)>2 or 'X' in str((A[i][-1 if x else 0][0],A[j][-1 if y else 0][0]))
        if not al: continue
        a,ga,i,x=rd(i,x,True); b,gb,j,y=rd(j,y,False)
        if (i,x,j,y) in seen or i==j: continue
        seen.add((i,x,j,y)); K['all']+=1; na,ma=cr(i,x,True); nb,mb=cr(j,y,False); st='ok'
        if a is None or b is None: st='NOT JUDGED'
        else:
            K['judged']+=1
            if a[1]>sum(b): st='reading: %d straight, %d behind'%(a[1],sum(b)); K['reading']+=1
        ps=''
        if ma is not None:
            K['plan']+=1
            if na-ma>nb: ps='plan: %d straight, %d behind'%(na-ma,nb); K['plan bad']+=1
        o.append((st,ps,n,i,j,S.T3(a),S.T3(b),na,ma,nb,ga+gb,*[round(v) for v in c.N[n]]))
print('%s: judged %d of %d crossing passages (each direction by itself) on the reading, %d on the plan (the others have the map has its own lane set there)'%(ST,K['judged'],K['all'],K['plan'])); print('a straight lane ends at the crossing: reading %d, plan %d'%(K['reading'],K['plan bad']))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('reading','plan','node','from','to','photo before (left through right)','photo behind','car lanes before','only turning','behind','sure','x','z')]+sorted(o,key=str))
for q in sorted(o,key=str):
    if q[0]!='ok' or q[1]: print(*q)
