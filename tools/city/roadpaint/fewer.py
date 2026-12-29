# fewer.py WAYS_NEW WAYS_TODAY PLAN "STREET"|all : pieces where the new plan has FEWER car lanes than today's game, with what the photo says there. First line: how many pieces were compared.
import sys; A,B,PL,ST=sys.argv[1:5]; sys.argv=['x']; import streetnum as S,isl,collections
c=S.city(); Z=[]
for f in(A,B):
    D=collections.Counter()
    for t,k,_,P in isl.ways(f):
        if t=='L': D[k[0],k[1]>0]+=1
    Z.append(D)
N,T=Z; own=[e['i'] for e in c.E if (ST=='all' or e['name']==ST) and not e['link']]; nd=collections.defaultdict(list)
for e in c.E: nd[e['a']].append(e['i']); nd[e['b']].append(e['i'])
ids=set(own)
if ST!='all':
    for i in own:
        for n in(c.E[i]['a'],c.E[i]['b']):
            if len(nd[n])==2: ids|=set(nd[n])
cmp_=[i for i in ids if (N[i,True]+N[i,False]) and (T[i,True]+T[i,False])]; print('compared %d of %d pieces'%(len(cmp_),len(ids))); M=S.mine(c,cmp_); from street import Lanes; r=Lanes(PL).r
for i in sorted(cmp_):
    n=(N[i,True],N[i,False]); t=(T[i,True],T[i,False])
    if n[0]<t[0] or n[1]<t[1]:
        q=[(a,b,S.T3(x[0]),S.T3(x[1])) for a,b,x in S.runs(M[i]) if x[0]!='X']; print(i,c.E[i]['name'],round(c.L[i]),'m | today',t,'new',n,'| photo',[z for z in q if z[1]-z[0]>5][:4])
