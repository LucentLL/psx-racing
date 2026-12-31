# leftcurb.py TABLE CURB CITY OUT.tsv : the table's left edge against the surveyed left curb, every station of the lap; stretches more than 2 ft off
import sys,csv,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[2]); T=collections.defaultdict(list); [T[q['road']].append(q) for q in csv.DictReader(open(A[0]),delimiter='\t')]; ids={int(q['piece']) for v in T.values() for q in v}; C=collections.defaultdict(list)
for q in csv.DictReader(open(A[1]),delimiter='\t'):
    i=int(q['piece'])
    if i in ids and q['left_m'] and q['left_kind'] in('curb','median'): C[i].append((float(q['s_m']),float(q['left_m'])))
f=lambda v:float(v) if v else np.nan; out=[]; nall=0
for nm,v in T.items():
    run=[]
    def end():
        if len(run)>=4: out.append((nm,run[0][0],run[-1][0],len(run),float(np.median([r[1] for r in run])),run[len(run)//2][2],float(np.median([r[3] for r in run]))))
        run.clear()
    for q in v:
        i=int(q['piece']); s=f(q['piece_s_m']); x=np.array([f(q['left_edge_x']),f(q['left_edge_z'])]); y=np.array([f(q['yellow_x']),f(q['yellow_z'])]); z=C.get(i)
        if not z or not np.isfinite(x).all() or q['open_at_the_median']=='1': end(); continue
        k=min(z,key=lambda t:abs(t[0]-s))
        if abs(k[0]-s)>1.6: end(); continue
        P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; ss=min(max(k[0],.05),L-.05); t=np.array(St.tan(P,ss)); n=np.array([-t[1],t[0]]); p=St.at(P,[ss])[0]+n*k[1]; d=float((x-p)@n)/.3048; g=float((p-y)@n)/.3048; nall+=1
        if 2<abs(d)<12: run.append((int(q['station_m']),d,(round(float(x[0])),round(float(x[1]))),g))
        else: end()
    end()
with open(A[3],'w') as h: print('road\tfrom\tto\tn\tleft_edge_beyond_curb_ft\tplace\tcurb_beyond_yellow_ft',file=h); [print(*[('%.1f'%v if isinstance(v,float) else v) for v in o],sep='\t',file=h) for o in out]
print('stations compared',nall,'of',sum(map(len,T.values())),'| stretches',len(out),'length m',2*sum(o[3] for o in out)); [print(o[0],o[1],o[2],'%.1f ft'%o[4],o[5],'curb %.1f ft left of yellow'%o[6]) for o in sorted(out,key=lambda o:-abs(o[4])*o[3])[:32]]
