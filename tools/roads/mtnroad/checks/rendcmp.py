import re,collections,sys
def rd(f):
    o=[]
    for l in open(f,encoding='utf-8'):
        q=l.rstrip('\n').split('\t'); o.append(dict(p=q[0],on=q[1]=='1',sh=q[2],m=q[4],v=int(q[5]),st=int(q[6]),ix=q[7],b=[float(x) for x in q[8].split()],mt=[x.rsplit(':',2) for x in q[9].split(',')] if q[9] else []))
    return o
A,B=rd('perf/rend_old.txt'),rd('perf/rend_new.txt')
def agg(R):
    C=collections.defaultdict(lambda:[0,0,0,0,0])
    for r in R:
        if not r['on']: continue
        k='/'.join(re.sub(r'-?\d+','N',x) for x in r['p'].split('/')[:3]); c=C[k]; tri=sum(int(m[2]) for m in r['mt'] if m[0]!='none'); c[0]+=1; c[1]+=len(r['mt']); c[2]+=(r['sh']!='Off')*len(r['mt']); c[3]+=tri; c[4]+=r['v']*r['st']
    return C
a,b=agg(A),agg(B); print('%-48s old: objects slots shadow tris MB | new'%'group')
for k in sorted(set(a)|set(b),key=lambda k:-abs(a[k][3]-b[k][3])-abs(a[k][4]-b[k][4])/50):
    if a[k]!=b[k]: print('%-48s %4d %4d %4d %8d %6.1f | %4d %4d %4d %8d %6.1f'%(k[:48],*a[k][:4],a[k][4]/1e6,*b[k][:4],b[k][4]/1e6))
print('all',[sum(c[i] for c in a.values()) for i in range(4)],[sum(c[i] for c in b.values()) for i in range(4)])
qa=collections.Counter((m[0],m[1]) for r in A if r['on'] for m in r['mt']); qb=collections.Counter((m[0],m[1]) for r in B if r['on'] for m in r['mt']); print('materials:',[(k,qa[k],qb[k]) for k in set(qa)|set(qb) if qa[k]!=qb[k]])
print('index kinds',collections.Counter(r['ix'] for r in A),collections.Counter(r['ix'] for r in B)); print('strides',collections.Counter(r['st'] for r in A),collections.Counter(r['st'] for r in B))
