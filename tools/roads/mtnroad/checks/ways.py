# ways.py <trace.csv> <from m> [t0 t1 step] : every car beyond a place: time:s/across/kmh
import sys,csv,collections
a=float(sys.argv[2]); t0,t1,st=(list(map(float,sys.argv[3:6]))+[0,1e9,6][len(sys.argv)-3:])[:3]; C=collections.defaultdict(list)
for r in csv.DictReader(open(sys.argv[1])):
    t=float(r['t'])
    if float(r['s'])>a and t0<=t<=t1: C[r['car'].replace('TRAFFIC ','').replace('Traffic_','')].append((t,float(r['s']),float(r['lat']),float(r['kmh'])))
for c,l in sorted(C.items(),key=lambda q:q[1][0][0]):
    o=[];n=-1
    for x in l:
        if x[0]>=n: o.append('%.0f:%d/%+.1f/%d'%x); n=x[0]+st
    print('%-26s'%c[:26],' '.join(o)[:900])
