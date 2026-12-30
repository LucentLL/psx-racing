# reach.py TABLE.. : share of the roadway that lies within R meters of a sure reading (same piece, same direction); base = every row of the table (each stands for its own stretch) ; longest stretches without one
import sys,csv,collections; import numpy as np
for f in sys.argv[1:]:
    D=collections.defaultdict(list)
    for r in csv.DictReader(open(f,encoding='utf-8'),delimiter='\t'): D[r['edge'],r['direction']].append((float(r['s_from_a_m']),r['sure']=='1',r['lines_between_lanes_m'].strip()!=''))
    T=0.; H={15:0.,30:0.,60:0.}; big=[]
    for k,v in D.items():
        v.sort(); s=np.array([x[0] for x in v]); st=np.median(np.diff(s)) if len(s)>1 else 12.; ok=s[[x[1] for x in v]]; T+=st*len(s)
        d=np.array([np.abs(ok-x).min() if len(ok) else 1e3 for x in s]); 
        for R in H: H[R]+=st*(d<=R).sum()
        if not len(ok): big.append((st*len(s),k[0]+k[1]))
    big.sort(reverse=True); print('%-34s rows %.1f km | within 15 m %2.0f %% | 30 m %2.0f %% | 60 m %2.0f %% | pieces without any sure reading %d = %.1f km, longest %s'%(f[4:],T/1000,*[100*H[R]/T for R in (15,30,60)],len(big),sum(b[0] for b in big)/1000,[(b[1],round(b[0])) for b in big[:4]]))
