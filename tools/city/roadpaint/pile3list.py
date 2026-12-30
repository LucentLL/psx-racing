# pile3list.py : what of tmp/need2.tsv is in no folder yet -> folders 29 on, appended to tmp/pile2_list.tsv: first where state and map differ (six neighbors of one street together, near Uptown first), then where only the map speaks on main roads, race routes and near Uptown first. Every tenth stretch for both readers, two control pieces per folder.
import csv,collections,random,sys; sys.path[:0]=['.']; sys.argv=['x']; import streetnum as S,numpy as np; c=S.city(); RND=random.Random(1232); FM=9800.; F0=29
OLD=[r for r in csv.DictReader(open('tmp/pile2_list_to28.tsv',encoding='utf-8'),delimiter='\t')]; have=collections.defaultdict(list); [have[int(r['piece'])].append((float(r['from']),float(r['to']))) for r in OLD]; used={int(r['piece']) for r in OLD}
P=collections.defaultdict(list)
for r in csv.DictReader(open('tmp/need2.tsv',encoding='utf-8'),delimiter='\t'):
    w=r['why']; i=int(r['piece']); a,b=float(r['from']),float(r['to'])
    if w=='freeway map only': continue
    if sum(max(0,min(b,y)-max(a,x)) for x,y in have.get(i,()))>.6*(b-a): continue
    P[i].append([i,r['street'],a,b,w,1 if w=='map only' else 0])
G=collections.defaultdict(list)
for i,v in P.items():
    o=[]; L=c.L[i]
    for r in sorted(v,key=lambda r:r[2]):
        if o and r[2]<=o[-1][3]+60: o[-1][3]=max(o[-1][3],r[3]); o[-1][5]=min(o[-1][5],r[5])
        else: o.append(list(r))
    for r in o:
        if r[3]-r[2]<30: m=(r[2]+r[3])/2; r[2],r[3]=max(0,m-15),min(L,m+15)
        if r[2]<25: r[2]=0.
        if L-r[3]<25: r[3]=round(L,1)
    G[min(r[5] for r in o),o[0][1]].append((i,o))
def along(v):
    M=np.array([c.P[i][len(c.P[i])//2][:2] for i,_ in v],float); M=M-M.mean(0); d=np.linalg.svd(M,full_matrices=False)[2][0] if len(v)>1 else np.array([0,1.]); return [v[j] for j in np.argsort(M@d)]
ln=lambda o:sum(r[3]-r[2] for r in o); order=[]
far=lambda v:float(np.median([np.hypot(*c.P[i][len(c.P[i])//2][:2]) for i,_ in v]))   # Uptown is the map's origin
for (p,st),v in G.items():
    v=along(v); order+=[(p,far(v[a:a+6]),v[a:a+6]) for a in range(0,len(v),6)]
order.sort(key=lambda q:(q[0],q[1])); key=collections.defaultdict(list)
for l in open('rd10/race7.txt',encoding='utf-8'): q=l.rstrip('\n').split('|'); key[int(q[0])].append((float(q[1]),float(q[2]),q[3],q[4],q[5]))
CT=[i for i,v in key.items() if all(z[3]=='S' for z in v) and 60<=c.L[i]<=290 and i not in P and i not in used and any(z[2]!='J' for z in v)]; RND.shuffle(CT)
F={'A':[[],0.,F0],'B':[[],0.,F0]}; n=0; out=[]; ci=0
def close(h):
    global ci
    L,m,f=F[h]
    if not L: return
    for i in CT[ci:ci+2]: L.insert(RND.randrange(2,len(L)) if len(L)>3 else len(L),(i,[[i,'',0.,round(c.L[i],1),'control',0]],'control'))
    ci+=2; k=0
    for i,o,kd in L:
        for r in o: k+=1; out.append((h,f,k,i,round(r[2],1),round(r[3],1),kd or r[4]))
    F[h][:]=[[],0.,f+1]
for p,_,v in order:
    h=min(F,key=lambda h:(F[h][2],F[h][1]))
    for i,o in v:
        n+=1
        for q in('AB' if n%10==5 else h): F[q][0].append((i,o,'both' if n%10==5 else '')); F[q][1]+=ln(o)
    for q in 'AB':
        if F[q][1]>FM: close(q)
close('A'); close('B'); H=['reader','folder','place','piece','from','to','kind']
csv.writer(open('tmp/pile2_list.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([H]+[[r[h] for h in H] for r in OLD]+out)
with open('tmp/pile2_key.tsv','a') as f: [print(i,*z,sep='\t',file=f) for i in CT[:ci] for z in key[i]]
D=collections.defaultdict(lambda:[0,0.,collections.Counter()])
for h,f,k,i,a,b,kd in out: q=D[h,f]; q[0]+=1; q[1]+=(b-a)/1609.34; q[2][kd]+=1
for k,q in sorted(D.items(),key=lambda x:(x[0][1],x[0][0])): print('%s%02d %3d stretches %.1f mi'%(k[0],k[1],q[0],q[1]),dict(q[2].most_common(4)))
