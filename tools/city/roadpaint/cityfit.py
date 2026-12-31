# cityfit.py CURB.tsv OUT.tsv NAME : room between the surveyed curbs against the lane count (photo readers, state table, map), every 2 m. Room less gutters divided by the lanes there = the lane width that would come out. Under 10 ft: the count or the curb is wrong
import sys,csv,collections,numpy as np; CF,OUT,NM=sys.argv[1:4]; sys.argv=['x']; sys.path[:0]=['.']; import street as St,profile as PF,roadline as RL
T='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10c/Assets/PSXRacing/Resources/'; c=St.City(T+'charlotte_city.bytes'); PL=St.Lanes(T+'charlotte_laneplan_read.bytes'); c.L=[e['length'] for e in c.E] if not hasattr(c,'L') else c.L
rd=PF.Read(c,['rd10/city_all.txt']); C=collections.defaultdict(list); g=lambda v:float(v) if v else np.nan
for q in csv.DictReader(open(CF),delimiter='\t'): C[int(q['piece'])].append((g(q['s_m']),int(q['crossing'] or 0),g(q['right_m']),q['right_kind'],g(q['left_m']),q['left_kind'],g(q['right_bay_depth_m']),g(q['left_bay_depth_m'])))
f=open(OUT,'w',newline='\n'); print('piece\tname\toneway\tlen\tn\troom_ft\tlane_ft_median\tlane_ft_10pc\tkinds\tsource',file=f); FT=.3048; H=collections.Counter(); k0=collections.Counter()
for i,v in sorted(C.items()):
    e=c.E[i]
    if NM!='*' and e['name']!=NM: continue
    F,B=rd.piece(i); W=[]; N=[]
    for s,x,r,rk,l,lk,rb,lb in v:
        m=min(len(F)-1,int(s)); a=F[m]; b=B[m]; k0[rk,lk]+=1
        if x or a is None or a=='J' or not np.isfinite(r) or not np.isfinite(l): continue
        if not e['oneway'] and (b is None or b=='J'): continue
        n=sum(a)+(0 if e['oneway'] else sum(b)); N.append(n); W.append((r+l)/FT-(3 if e['oneway'] else 4))
    if len(W)<4: H['no width']+=1; print(i,e['name'],e['oneway'],round(c.L[i]),'','','','','','too few places with both curbs',sep='\t',file=f); continue
    W=np.array(W); N=np.array(N); q=W/N; md=float(np.median(q)); H['%s %s'%('one way' if e['oneway'] else 'two ways','<9' if md<9 else '9-10' if md<10 else '10-12.5' if md<12.5 else '12.5-15' if md<15 else '>15')]+=1
    print(i,e['name'],e['oneway'],round(c.L[i]),'/'.join(map(str,sorted(set(N.tolist())))),'%.0f'%np.median(W),'%.1f'%md,'%.1f'%np.percentile(q,10),'','',sep='\t',file=f)
print(dict(H)); print(k0.most_common(12))
