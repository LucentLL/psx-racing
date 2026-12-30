# joint10.py : at every plain joint of the trial streets the lanes read before and behind it have to be the same; and what the sets lay there (missing lanes taken off)
import sys; sys.argv=['x','tmp/x.bytes','tmp/x.tsv']; exec(open('set11.py').read().split("\nif __name__=='__main__':")[0])
IN=collections.defaultdict(list); OUT=collections.defaultdict(list); DEG=collections.Counter()
for i,e in enumerate(c.E):
    DEG[e['a']]+=1; DEG[e['b']]+=1
    if e['oneway']: IN[e['b']].append(i); OUT[e['a']].append(i)
def ends(i):
    k,d=make(i); p,st=game(i); L,o=segs(i)
    if k=='ok': s=d['N']-d['miss'][0][0]-d['miss'][1][0]; t=d['N']-d['miss'][0][1]-d['miss'][1][1]
    else: s=t=PR[p][2]
    a=o[0] if o and o[0][0]<20 else None; b=o[-1] if o and o[-1][1]>L-20 else None
    return s,t,a,b,k
n=0; bad=0
for x in sorted(IN):
    if DEG[x]!=2 or len(IN[x])!=1 or len(OUT[x])!=1: continue
    i,j=IN[x][0],OUT[x][0]
    if not(R.get(i) or R.get(j)): continue
    A=ends(i); B=ends(j); n+=1; pa,pb=A[3],B[2]
    rd='' if pa is None or pb is None else ('read %d|%d'%(sum(pa[2:5]),sum(pb[2:5])) if sum(pa[2:5])!=sum(pb[2:5]) else 'same')
    if A[1]!=B[0]: bad+=1; print('node',x,c.E[i]['name'][:14],i,'->',j,'built %d->%d'%(A[1],B[0]),rd,'|',' '.join(['>l']*pa[2]+['>']*pa[3]+['>r']*pa[4])+' ('+pa[5]+')' if pa else '-','|',' '.join(['>l']*pb[2]+['>']*pb[3]+['>r']*pb[4])+' ('+pb[5]+')' if pb else '-',A[4] if A[4]!='ok' else '',B[4] if B[4]!='ok' else '')
print(n,'joints,',bad,'with another count')
S=set()
for ln in open('tmp/joint10.txt',encoding='utf-8'):
    q=ln.split()
    if q[0]!='node': continue
    a=q.index('->'); i,j=int(q[a-1]),int(q[a+1])
    for z in(i,j):
        if make(z)[0] in('no reading','end not read','start not read','place of the change not read') and z not in hands: S.add(z)
o=[]
for i in sorted(S):
    L=cum(c.P[i])[-1]; s=0.
    for a,b,*_ in merge(i)+[(L,L)]:
        if a-s>8: o.append((i,max(0,s-6),min(L,a+6)))
        s=max(s,b)
print(len(S),'pieces to read as neighbors,',round(sum(b-a for i,a,b in o)/1000,1),'km'); open('tmp/miss5.txt','w',newline='\n').write('\n'.join('%d:%.0f-%.0f'%q for q in o)+'\n')
