# curbcmp.py : the profile's two pavement edges against GROUND's curb points (only what = curb): median and places over one lane's width -> OUT.tsv
import sys; out=sys.argv[1]
import lap7,numpy as np,csv,collections,profile as PF
O,c=lap7.roads(False); R=list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv',encoding='utf-8'),delimiter='\t')); po={i:(nm,f) for nm,r in O.items() for i,f in r.ch}; D=collections.defaultdict(list); no=collections.Counter()
for r in R:
    i=int(r['piece'])
    if i not in po: no[i]+=1; continue
    nm,f=po[i]; 
    if r['what']!='curb': continue
    A=O[nm]; z=np.array([float(r['x']),float(r['z'])]); j=np.hypot(*(A.B.M-z).T).argmin(); y=(z-A.B.M[j])@A.B.N[j]; e='L' if r['edge'].startswith('median') else 'R'; v=(A.EL if e=='L' else A.ER)[j]
    if np.isfinite(v): D[nm,e].append((int(j),float(y-v) if e=='L' else float(v-y),i,r['source']))
f=open(out,'w'); print('road\tedge\tfrom_m\tto_m\tpiece\tcurb_outside_profile_m\tsource',file=f)
for (nm,e),v in sorted(D.items()):
    v.sort(); d=np.array([x[1] for x in v]); print('%-16s %s %3d points: curb beyond the profile, median %+.2f m, 10%% %+.2f, 90%% %+.2f; over 3.6 m: %d'%(nm,'median edge' if e=='L' else 'outer edge ',len(v),np.median(d),np.percentile(d,10),np.percentile(d,90),(np.abs(d)>3.6).sum()))
    g=[]
    for x in v:
        if abs(x[1])>3.6:
            if g and x[0]-g[-1][-1][0]<30 and (x[1]>0)==(g[-1][-1][1]>0): g[-1].append(x)
            else: g.append([x])
    for q in g: print('    %d-%d pieces %s: %+.1f m (%s, %d points)'%(q[0][0],q[-1][0],sorted({x[2] for x in q}),np.median([x[1] for x in q]),q[0][3],len(q))); print(nm,'median' if e=='L' else 'outer',q[0][0],q[-1][0],' '.join(map(str,sorted({x[2] for x in q}))),'%.1f'%np.median([x[1] for x in q]),q[0][3],sep='\t',file=f)
print('pieces of the curb file not in the six roads',dict(no))
