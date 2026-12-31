# uc/rowwidth.py DATA OUTLINES.json PROFILE.tsv : does every row of an outline reach from edge to edge of the lane plan's road? (12-30: 11027's row ended at the street's axis: the lines left of it were painted by nobody)
import sys,csv,json,numpy as np; f=lambda s:float(s) if s else np.nan; J=json.load(open(sys.argv[2])); P={}
for r in csv.DictReader(open(sys.argv[3]),delimiter='\t'): P.setdefault(int(r['piece']),[]).append([f(r[q]) for q in('piece_s_m','left_edge_x','left_edge_z','right_edge_x','right_edge_z')])
bad=0
for j in J:
    for r in j['rows']:
        if r['piece'] not in P: continue
        a=np.array(sorted(P[r['piece']])); a=a[np.isfinite(a).all(1)]
        if not len(a) or r['s']<a[0,0]-2 or r['s']>a[-1,0]+2: print(j['junction'],r['piece'],'no plan edge there'); continue
        l=np.array([np.interp(r['s'],a[:,0],a[:,i]) for i in(1,2)]); rr=np.array([np.interp(r['s'],a[:,0],a[:,i]) for i in(3,4)]); L,R=(np.array(r['left']),np.array(r['right'])); A,B=(L,R) if r['end']=='a' else (R,L)   # A = left of travel
        u=(rr-l)/np.hypot(*(rr-l)); p,q=(A-l)@u,(B-rr)@u; w=p>.6 or q<-.6; bad+=w; print(j['junction'],r['piece'],r['end'],'%.0f'%r['s'],'row %.1f wide, plan %.1f; starts %+.2f m, ends %+.2f m against the plan edges (+ = right)'%(np.hypot(*(L-R)),np.hypot(*(rr-l)),p,q),'<-- SHORT' if w else '')
print(bad,'rows short')
