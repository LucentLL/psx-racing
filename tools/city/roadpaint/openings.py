# openings.py OUT.tsv : at every opening with a guide island: the turn lane's two lines and the line at the left of the through lanes, every 2 m, world places; to 40 m behind the opening for the through lane
import sys; OUT=sys.argv[1]; sys.argv=['x']; import lap7,numpy as np; O,c,cut=lap7.final(); n=0
with open(OUT,'w') as f:
    print('place\troad\tline\tmetre_on_road\tx\tz',file=f)
    for nm,r in O.items():
        for a_,k_,st,y,e,sp in r.seps():
            z=next(z for z in r.slots if z.kind=='L' and z.k==k_ and z.o0-30<a_<z.c0+30); b=next(q for q in r.band if q[0] is z); th=r.r0-(k_+1)*r.w; w=[int(q) for q in np.arange(z.o0,z.c1+.1,2)]; p=r.B.M[int(z.c1)]; name='%d,%d'%tuple(p)
            for t,Y,g in(('turn lane, left (median) line',b[1],w),('turn lane, right line',b[2],w),('through lanes, left line',th,[int(q) for q in np.arange(z.o0,min(r.L,z.c1+40),2)])):
                M=r.xy(Y)
                for q in g:
                    if np.isfinite(M[q]).all(): print(name,nm,t,q,*['%.2f'%v for v in M[q]],sep='\t',file=f); n+=1
            print(name,nm,[round(float(v)) for v in(z.o0,z.o1,st[0],z.c1)])
print(n,'places')
