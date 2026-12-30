# cutprof.py IN.tsv OUT.tsv CUTS.json : a profile by piece and meters, carried over to the cut pieces (cuts in the order they were made)
import sys,json
C=json.load(open(sys.argv[3]))['cuts']; n=m=0; o=[]; c=None
for l in open(sys.argv[1],encoding='utf-8'):
    f=l.rstrip('\n').split('\t')
    if c is None: c=f; ie=f.index('piece'); is_=f.index('piece_s_m'); o.append(l); continue
    e=e0=int(f[ie]); s=float(f[is_])
    for a,x,g,L in C:
        if e==a and s>x: e=g; s-=x
    n+=1
    if e!=e0: m+=1; f[ie]=str(e); f[is_]='%.2f'%s; l='\t'.join(f)+'\n'
    o.append(l)
open(sys.argv[2],'w',encoding='utf-8',newline='').writelines(o); print(n,'rows',m,'moved over')
