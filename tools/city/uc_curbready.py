# uc/curbready.py OUT.tsv : the runs of outer curb over 6 ft off the survey (cc_streets.tsv) with what is known about the lanes there: sure count from the photos (lanepile "yes"), else state table = map, else nothing
import glob,csv,collections,shapely,sys
R=[r for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/cc_streets.tsv',encoding='utf-8'),delimiter='\t')]; D={'photo':collections.defaultdict(list),'state':collections.defaultdict(list)}; wit=collections.Counter()
for f in glob.glob('C:/Users/mcgee/PSXWork/lanepile/*/answers.txt'):
    for l in open(f,encoding='utf-8',errors='replace').read().splitlines():
        q=[x.strip() for x in l.split('|')]
        if len(q)>5 and q[0].isdigit() and q[5].lower().startswith('yes'):
            try: D['photo'][q[0]].append((float(q[1]),float(q[2])))
            except ValueError: pass
for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t'):
    wit[r['witness']]+=1
    if r['witness']=='agree': D['state'][r['piece']].append((float(r['from_m']),float(r['to_m'])))
line=lambda I: shapely.unary_union([shapely.LineString([(a,0),(b,0)]) for a,b in I if b>a]) if I else shapely.Point(-9e9,0)
s=collections.defaultdict(lambda:[0,0,0]); O=[]
for r in R:
    m=float(r['m']); g=shapely.LineString([(float(r['s0']),0),(float(r['s1']),0)]); L=max(g.length,1e-6); a=line(D['photo'][r['piece']]); b=line(D['state'][r['piece']]); x=a.intersection(g).length/L; y=g.difference(a).intersection(b).length/L; c=s[r['cls']]; c[0]+=m; c[1]+=m*x; c[2]+=m*y; O.append(list(r.values())[:11]+['%.2f'%x,'%.2f'%y])
print(wit.most_common(6)); print('class: miles over 6 ft | sure photo count | else state = map | nothing'); f=1609.34
for k,v in sorted(s.items()): print(k,*['%.1f'%(x/f) for x in v],'%.1f'%((v[0]-v[1]-v[2])/f))
v=[sum(q[i] for q in s.values())/f for i in range(3)]; print('all',*['%.1f'%x for x in v],'%.1f'%(v[0]-v[1]-v[2]))
open(sys.argv[1],'w',encoding='utf-8').write('\t'.join(list(R[0])[:11]+['share_photo_count','share_state_agrees'])+'\n'+''.join('\t'.join(o)+'\n' for o in O))
