import csv,collections,sys,math
f=lambda p:(lambda d:[d[q['road']].append(q) for q in csv.DictReader(open(p),delimiter='\t')] and d)(collections.defaultdict(list)); A,B=f(sys.argv[1]),f(sys.argv[2])
print('gone',[k for k in A if k not in B],'new',[k for k in B if k not in A]); K=('left_edge','yellow','right_edge')
for r in B:
    if r not in A: continue
    a={int(q['station_m']):q for q in A[r]}; n=0; mx=0; op=0; w=[]
    for q in B[r]:
        o=a.get(int(q['station_m']))
        if not o: n+=1; continue
        if o['open_at_the_median']!=q['open_at_the_median']: op+=1; w.append(int(q['station_m']))
        for k in K:
            if o[k+'_x'] and q[k+'_x']: mx=max(mx,math.hypot(float(o[k+'_x'])-float(q[k+'_x']),float(o[k+'_z'])-float(q[k+'_z'])))
    if len(A[r])!=len(B[r]) or n or mx>.03 or op: print(r,len(A[r]),'->',len(B[r]),'largest move %.2f m'%mx,'open changed',op,w[:6],'pieces',sorted({q['piece'] for q in B[r]})[:12])
