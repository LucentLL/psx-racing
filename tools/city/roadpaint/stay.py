# stay.py TABLE : what the pieces that stay as today cost in curb that must move (ORDER.tsv, status read), longest first
import sys,csv,collections; T=sys.argv[1]
O=list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/ORDER.tsv',encoding='utf-8'),delimiter='\t'))
need=collections.Counter()
for r in O:
    if r['trial'] and r['status']=='read': need[int(r['piece'])]+=float(r['s1'])-float(r['s0'])
t=list(csv.DictReader(open(T,encoding='utf-8'),delimiter='\t')); rd=collections.defaultdict(list)
for r in csv.reader(open('tmp/rdplan.tsv',encoding='utf-8'),delimiter='\t'): rd[int(r[0])].append('%s-%s %s%s'%(r[5],r[6],r[7],' ('+r[10]+')' if len(r)>10 and r[10] else ''))
K=collections.Counter()
for r in t: K[r['do']]+=need.get(int(r['piece']),0)
print({k:round(v/1000,1) for k,v in K.items()},'needed in all',round(sum(need.values())/1000,1),'pieces needed without a row',sum(1 for i in need if i not in {int(r['piece']) for r in t}))
for r in sorted(t,key=lambda r:-need.get(int(r['piece']),0)):
    i=int(r['piece'])
    if r['do']=='stay' and need.get(i,0)>0: print(i,r['street'][:12],r['length_m'],'today',r['lanes_today'],'|',r['why'],'| need %d |'%need[i],'; '.join(rd[i])[:420])
