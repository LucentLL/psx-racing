# GROUND's ORDER.tsv, ten trial streets: what of it is covered by the readings
import csv,collections,re
R=collections.defaultdict(list)
for r in csv.reader(open('rd10_all.tsv',encoding='utf-8'),delimiter='\t'): R[int(r[0])].append((float(r[1]),float(r[2]),r[3],r[4],r[5],r[6]))
O=[r for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/ORDER.tsv',encoding='utf-8'),delimiter='\t') if r['trial'] and r['trial'].strip()]
print(len(O),collections.Counter(r['trial'] for r in O).most_common(12)); t=collections.defaultdict(lambda:[0,0,0,0]); miss=[]
for r in O:
    i=int(r['piece']); a,b=float(r['s0']),float(r['s1']); 
    if r['status']!='read': t[r['name']][2]+=b-a; continue
    cov=sum(max(0,min(b,y)-max(a,x)) for x,y,s,g,_,_ in R[i] if g in 'SL' and '?' not in s); cov=min(cov,b-a)
    t[r['name']][0]+=b-a; t[r['name']][1]+=cov
    if cov<.6*(b-a): miss.append((b-a-cov,i,a,b,r['name'],r['side'],r['off_ft'],r['lanes_now']))
for k,v in sorted(t.items(),key=lambda z:-z[1][0]): print('%-32s need %.1f km, read %.1f km; already "take" %.1f km'%(k,v[0]/1000,v[1]/1000,v[2]/1000))
print(len(miss),'%.1f km open'%(sum(m[0] for m in miss)/1000))
open('tmp/miss.txt','w').write('\n'.join('%d:%d-%d'%(m[1],max(0,m[2]-12),m[3]+12) for m in sorted(miss,key=lambda m:(m[4],m[1],m[2])) if m[5]=='R' or m[1] not in set(q[1] for q in miss if q[5]=='R'))+'\n')
for m in sorted(miss,reverse=True)[:25]: print(*m,sep='\t')
