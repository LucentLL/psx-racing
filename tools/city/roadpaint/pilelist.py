# pilelist.py : tmp/pile_need.tsv -> two halves (A, B) in folders of about 12 pictures; every tenth piece in both; 40 control pieces (read by two people before, all sure) in both. Writes tmp/pile_list.tsv (reader, folder, place in folder, piece, from, to, kind) and tmp/pile_key.tsv (the answers; stays here)
import sys,csv,collections,random,math; sys.argv=['x']; import streetnum as S; c=S.city(); RND=random.Random(1230)
Q=['Providence Road','South Tryon Street','Albemarle Road','University City Boulevard','Wilkinson Boulevard','Brookshire Boulevard','North Tryon Street','Sharon Road','Park Road']
N=[(int(r['piece']),r['street'],float(r['from']),float(r['to']),r['why']) for r in csv.DictReader(open('tmp/pile_need.tsv',encoding='utf-8'),delimiter='\t')]
P=collections.defaultdict(list)
for r in N: P[r[0]].append(r)
for i,v in P.items():   # stretches of one piece less than 60 m apart are one stretch, none under 30 m
    o=[]; L=c.L[i]
    for _,st,a,b,why in sorted(v,key=lambda r:r[2]):
        if o and a<=o[-1][3]+60: o[-1][3]=max(o[-1][3],b); o[-1][4]='short?' if 'short?' in(why,o[-1][4]) else why
        else: o.append([i,st,a,b,why])
    for r in o:
        if r[3]-r[2]<30: m=(r[2]+r[3])/2; r[2],r[3]=max(0,m-15),min(L,m+15)
        if r[2]<25: r[2]=0.
        if L-r[3]<25: r[3]=round(L,1)
    P[i]=[tuple(r) for r in o]
def mid(i): p=c.P[i]; return p[len(p)//2]
def along(ids):
    import numpy as np
    M=np.array([mid(i) for i in ids],float); M=M-M.mean(0); d=np.linalg.svd(M,full_matrices=False)[2][0] if len(ids)>1 else np.array([0,1.]); return [ids[j] for j in np.argsort(M@d)]
import json; UC=json.load(open('tmp/uclap.json')); LAP=[i for i in UC['lap']+UC['opp'] if c.L[i]>12]; R7={int(l.split('|')[0]) for l in open('rd10/race7.txt',encoding='utf-8')}
for i in LAP:   # the lap of 12-30: every piece of its three streets that nobody has read, whole
    if i not in R7 or i in P: P[i]=[(i,'lap',0.,round(c.L[i],1),'lap')]
lap=along([i for i in LAP if i in P]); front=[i for i in P if i not in set(lap) and any(r[4]=='short?' for r in P[i])]; rest=[i for i in P if i not in set(front)|set(lap)]
order=[(-1,i) for i in lap]+[(k,i) for k,g in enumerate((front,rest)) for st in Q for i in along([i for i in g if P[i][0][1]==st]) if g] if True else None
H={'A':[],'B':[]}; km={'A':0.,'B':0.}; ln=lambda i:sum(r[3]-r[2] for r in P[i]); cur='A'; run=0
for n,(k,i) in enumerate(order):
    if k<0: 
        for h in 'AB': H[h].append((k,i,'both')); km[h]+=ln(i)
        continue
    if n%10==5: H['A'].append((k,i,'both')); H['B'].append((k,i,'both')); km['A']+=ln(i); km['B']+=ln(i); continue
    if run>=6: cur=min(km,key=km.get); run=0
    H[cur].append((k,i,'')); km[cur]+=ln(i); run+=1
# control pieces: whole piece read, two people the same and both sure (race7: "two readers"/"third look"/J only) or Eastway
key=collections.defaultdict(list)
for f in ('rd10/race7.txt',):
    for l in open(f,encoding='utf-8'):
        q=l.rstrip('\n').split('|'); key[int(q[0])].append((float(q[1]),float(q[2]),q[3],q[4],q[5]))
def kind(i,v):
    t=' '.join(z[2] for z in v); return ('two' if not c.E[i]['oneway'] else 'one')+('C' if ' C ' in t or ' Y ' in t else 'turn' if 'l' in t or 'r' in t else 'plain')
OK=collections.defaultdict(list)
for i,v in key.items():
    if all(z[3]=='S' for z in v) and 60<=c.L[i]<=290 and i not in P and any(z[2]!='J' for z in v): OK[kind(i,v)].append(i)
print('control candidates',{k:len(v) for k,v in OK.items()})
want={'oneturn':12,'oneplain':8,'twoturn':8,'twoplain':6,'twoC':6}; CT=[]
for k,n in want.items(): v=sorted(OK[k]); RND.shuffle(v); CT+=v[:n]
left=[i for k in OK for i in sorted(OK[k]) if i not in CT]; RND.shuffle(left); CT+=left[:40-len(CT)]; RND.shuffle(CT); print('control',len(CT),collections.Counter(kind(i,key[i]) for i in CT))
W=[('reader','folder','place','piece','from','to','kind')]; TOT=max(km.values())+sum(c.L[i] for i in CT); NF=round(TOT/9800); 
for rd in 'AB':
    U=H[rd]; tot=km[rd]; F=[[] for _ in range(NF)]; s=0.
    nct=[8]+[0]*(NF-1); 
    for z in range(32): nct[1+z%(NF-1)]+=1
    cm=[]; a=0
    for z in nct: cm.append(CT[a:a+z]); a+=z
    ctl=[sum(c.L[i] for i in q) for q in cm]; tgt=(tot+sum(ctl))/NF; f=0; m=ctl[0]
    for k,i,b in U:
        if m>=tgt and f<NF-1: f+=1; m=ctl[f]
        F[f].append((i,P[i],'lap' if k<0 else 'both' if b else 'front' if k==0 else '')); m+=ln(i)
    for f,(v,q) in enumerate(zip(F,cm)):
        for i in q: v.insert(RND.randrange(2,len(v)-1),(i,[(i,'',0.,round(c.L[i],1),'')],'control'))
        for n,(i,rs,kd) in enumerate(v):
            for r in rs: W.append((rd,f+1,n+1,i,r[2],r[3],kd or r[4]))
        print(rd,f+1,'pieces',len(v),'km %.1f'%(sum(r[3]-r[2] for _,rs,_ in v for r in rs)/1000),'control',len(q),'both',sum(k=='both' for *_,k in v))
csv.writer(open('tmp/pile_list.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows(W); csv.writer(open('tmp/pile_key.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','from','to','signs','grade','by')]+[(i,*z) for i in CT for z in sorted(key[i])])
