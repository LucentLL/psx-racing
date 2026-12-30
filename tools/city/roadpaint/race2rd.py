# race2rd.py OUT.txt : the race route readings of folders 1..6 in one file, per meter and direction, whole length = base.
# Two readers agree and both sure -> S. My third look with grade S (or "with sure" for that side) -> S. Folders 3-5: one sure reader, the other had only the not-sure strips and a random third (0.9 % different) -> S1.
# Everything else that has a number -> L (keeps today's lanes at a bake, listed); bridge -> U. Crossings -> J. Where the third look contradicts two sure readers it is printed, nothing is overruled silently.
import sys,csv,os,collections; OUT=sys.argv[1]; sys.argv=['x']; import streetnum as S
c=S.city(); D='C:/Users/mcgee/PSXWork/lanecount'; TH=collections.defaultdict(list)
for l in open('rd10_race_third.txt',encoding='utf-8'):
    q=l.rstrip('\n').split('|')
    if len(q)<5: sys.exit('unreadable: '+l)
    p=[tuple(int(z) for z in t.split()) for t in q[3].split('##')]; TH[int(q[0])].append((float(q[1]),float(q[2]),p,q[4],q[5] if len(q)>5 else ''))
def own6(ids):   # my own reading of folder 6
    g=S.glob.glob; S.glob.glob=lambda p:[f for f in g(p) if 'race7' not in f]+['rd10_race6.txt']; r=S.mine(c,ids); S.glob.glob=g; return r
import re
RC=re.compile(r'\bboth:|middle lane|center lane|centre lane',re.I); RY=re.compile(r'yellow hatched|hatched yellow|hatched area (between yellow lines )?in the middle|hatched space|between (the |two |its )?(faded |solid |worn )?yellow lines|middle strip|narrow painted median|second yellow line',re.I)
def mid(FF):   # what the readers say about the middle: C a lane for both, Y a strip between two yellow lines
    M=collections.defaultdict(list)
    for F in FF:
        for l in open(F,encoding='utf-8-sig'):
            q=[z.strip() for z in l.split('|')]
            if len(q)>=7 and q[0].isdigit():
                t='C' if RC.search(q[6]) else 'Y' if RY.search(q[6]) else ''
                if t: M[int(q[0])].append((float(q[1]),float(q[2]),t))
    return M
rows=[]; K=collections.Counter(); PK={}; clash=[]; lost=[]; seen=set()
def putrow(i,a,b,f,k,g,n): rows.append((i,a,b,f,k,g,n))
for n in (1,2,3,4,5,6):
    FA,FB=D+'1%d/answers.txt'%n,D+'2%d/answers.txt'%n; ids=[int(l.split('\t')[0]) for l in open(D+'1%d/pieces.tsv'%n).read().split('\n')[1:] if l.strip()]
    A=S.second(c,ids,[FA])[0]; B=S.second(c,ids,[FB])[0] if n<6 else own6(ids); one=n in(3,4,5); MD=mid([FA,FB] if n<6 else [FA]); k0=collections.Counter()
    for i in ids:
        if i in seen: sys.exit('piece twice %d'%i)
        seen.add(i); L=c.L[i]; w=L/len(A[i]); ow=c.E[i]['oneway']; st=[]
        for m,(a,b) in enumerate(zip(A[i],B[i])):
            cell=[]
            for k in (0,1)[:1 if ow else 2]:
                if n==6: b2=(b[k],b[2]=='S')
                else: b2=(b[k],b[2] in('y','wa'[k]))
                x,ox=a[k],a[2] in('y','wa'[k]); y,oy=b2; t=[r for r in TH[i] if r[0]-.6<=m+.5<=r[1]+.6 or (r[1]>L-1.5 and m+.5>=r[0])]; t=t[-1] if t else None
                tx=None if t is None or k>=len(t[2]) else t[2][k]; tg='' if t is None else 'S' if t[3]=='S' or k==0 and 'with sure' in t[4] else t[3]
                if a[0]=='X' and (b[0] is None or b[0]=='X'): v=('X','J')
                elif x is None and y is None and tx is None: v=(None,'other roadway')
                elif tx is not None and tg=='U': v=(tx,'covered')
                elif x not in(None,'X') and y not in(None,'X') and sum(x)==sum(y) and ox and oy:
                    v=(x,'two readers')
                    if tx is not None and tg=='S' and sum(tx)!=sum(x): clash.append((i,m,k,x,y,tx))
                elif tx is not None and tg=='S': v=(tx,'third look')
                elif tx is None and one and b[0] is None and ox and x not in(None,'X'): v=(x,'one sure reader')
                elif 'X' in (a[0],b[0]) and tx is None: v=('X','J')
                else: v=(tx if tx is not None else x if x not in(None,'X') else y,'open')
                K[v[1]]+=w; k0[v[1]]+=w; cell.append(v)
            if not ow:
                g={t for x,y,t in MD.get(i,()) if x-.6<=m+.5<=y+.6}; cell.append(('C' if 'C' in g else 'Y' if 'Y' in g else '','mid'))
            st.append(tuple(cell))
        for a,b,z in S.runs(st):
            cm=z[-1][0] if not ow else ''; z=z[:-1] if not ow else z
            for k,(x,why) in enumerate(z): 
                if why=='open' and b-a>=3: lost.append((n,i,c.E[i]['name'],('with','against')[k],a,b,'' if x is None else '%d %d %d'%x))
            x=[u[0] for u in z]
            if any(u is None and q[1]=='open' for u,q in zip(x,z)): f='?'
            elif x[0]=='X' or (len(x)>1 and x[1]=='X'): f='J'
            else:
                f=' '.join(['>l']*x[0][0]+['>']*x[0][1]+['>r']*x[0][2]) if x[0] else ''
                if len(x)>1 and x[1]: f=' '.join(['<r']*x[1][2]+['<']*x[1][1]+['<l']*x[1][0])+(' '+cm if cm else '')+' '+f
            why=[u[1] for u in z]; g='S' if all(q in('two readers','third look','J','other roadway') for q in why) else 'U' if 'covered' in why else 'L' if 'open' in why else 'S1'
            rows.append('%d|%s|%s|%s|%s|%s'%(i,a,b,f.strip(),g,' / '.join(dict.fromkeys(why))))
    s=sum(k0.values()); print('folder',n,'%.2f km of directions'%(s/1000),' | '.join('%s %.1f %%'%(k,100*v/s) for k,v in k0.most_common()))
s=sum(K.values()); print('ALL %.2f km of directions, %.2f km of road, %d pieces:'%(s/1000,sum(c.L[i] for i in seen)/1000,len(seen)),' | '.join('%s %.1f %%'%(k,100*v/s) for k,v in K.most_common()))
print('third look against two sure readers:',len(clash),'m',sorted({q[0] for q in clash}))
open(OUT,'w',encoding='utf-8').write('\n'.join(rows)+'\n'); csv.writer(open(OUT[:-4]+'_open.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('folder','piece','street','side','from','to','number')]+lost); print(len(rows),'rows;',len(lost),'open stretches of 3 m and more, %.0f m'%sum(q[5]-q[4] for q in lost))
