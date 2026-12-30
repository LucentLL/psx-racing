# pile2list.py : tmp/need2.tsv -> the readers' second pile, folders from 12 on: first the race routes (full count), then main roads that differ, by street. Every tenth stretch in both readers' folders, two control pieces per folder. Writes tmp/pile2_list.tsv, tmp/pile2_key.tsv
import sys,csv,collections,random; sys.path[:0]=['.']; sys.argv=['x']; import streetnum as S,numpy as np; c=S.city(); RND=random.Random(1231); FM=9800.; F0=12
N=[r for r in csv.DictReader(open('tmp/need2.tsv',encoding='utf-8'),delimiter='\t') if float(r['cover'])>.97]
def prio(w): return 0 if w=='race' else 1 if w=='race other half' else 2 if w=='race ramp' else 3 if w.startswith('differ') and not w.endswith('+2') and not w.endswith('+3') else 4 if w=='map only' else 5 if w.startswith('freeway differ') else 9
P=collections.defaultdict(list)
for r in N:
    if prio(r['why'])<9: P[int(r['piece'])].append([int(r['piece']),r['street'],float(r['from']),float(r['to']),r['why'],prio(r['why'])])
G=collections.defaultdict(list)
for i,v in P.items():   # stretches of one piece less than 60 m apart are one, none under 30 m
    o=[]; L=c.L[i]
    for r in sorted(v,key=lambda r:r[2]):
        if o and r[2]<=o[-1][3]+60: o[-1][3]=max(o[-1][3],r[3]); o[-1][5]=min(o[-1][5],r[5])
        else: o.append(list(r))
    for r in o:
        if r[3]-r[2]<30: m=(r[2]+r[3])/2; r[2],r[3]=max(0,m-15),min(L,m+15)
        if r[2]<25: r[2]=0.
        if L-r[3]<25: r[3]=round(L,1)
    G[min(r[5] for r in o)//3 if min(r[5] for r in o)<3 else min(r[5] for r in o),o[0][1]].append((i,o))
def along(v):
    M=np.array([c.P[i][len(c.P[i])//2][:2] for i,_ in v],float); M=M-M.mean(0); d=np.linalg.svd(M,full_matrices=False)[2][0] if len(v)>1 else np.array([0,1.]); return [v[j] for j in np.argsort(M@d)]
ln=lambda o:sum(r[3]-r[2] for r in o); order=[]
for (p,st),v in sorted(G.items(),key=lambda q:(q[0][0],-sum(ln(o) for _,o in q[1]))):
    v=along(v)
    for a in range(0,len(v),6): order.append((p,v[a:a+6]))   # six neighbors stay together
key=collections.defaultdict(list)
for l in open('rd10/race7.txt',encoding='utf-8'): q=l.rstrip('\n').split('|'); key[int(q[0])].append((float(q[1]),float(q[2]),q[3],q[4],q[5]))
CT=[i for i,v in key.items() if all(z[3]=='S' for z in v) and 60<=c.L[i]<=290 and i not in P and any(z[2]!='J' for z in v)]; RND.shuffle(CT)
W=[]; F={'A':[[],0.,F0],'B':[[],0.,F0]}; n=0; out=[]; ci=0
def close(h):
    global ci
    L,m,f=F[h]
    if not L: return
    for i in CT[ci:ci+2]: L.insert(RND.randrange(2,len(L)) if len(L)>3 else len(L),(i,[[i,'',0.,round(c.L[i],1),'control',0]],'control'))
    ci+=2; k=0
    for i,o,kd in L:
        for r in o: k+=1; out.append((h,f,k,i,round(r[2],1),round(r[3],1),kd or r[4]))
    F[h][:]=[[],0.,f+1]
for p,v in order:
    h=min(F,key=lambda h:(F[h][2],F[h][1])); 
    for i,o in v:
        n+=1; hs='AB' if n%10==5 else h
        for q in hs: F[q][0].append((i,o,'both' if len(hs)>1 else '')); F[q][1]+=ln(o)
    for q in 'AB':
        if F[q][1]>FM: close(q)
close('A'); close('B')
csv.writer(open('tmp/pile2_list.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('reader','folder','place','piece','from','to','kind')]+out)
with open('tmp/pile2_key.tsv','w') as f: [print(i,*z,sep='\t',file=f) for i in CT[:ci] for z in key[i]]
D=collections.defaultdict(lambda:[0,0.,collections.Counter()])
for h,f,k,i,a,b,kd in out: q=D[h,f]; q[0]+=1; q[1]+=(b-a)/1609.34; q[2][kd]+=1
for k,q in sorted(D.items(),key=lambda x:(x[0][1],x[0][0])): print('%s%02d %3d stretches %.1f mi'%(k[0],k[1],q[0],q[1]),dict(q[2].most_common(4)))
