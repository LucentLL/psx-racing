# w2t.py TAG OUT PIECES.txt : MEDIANS' dump of the car lines (ways_TAG.bin/.tsv) as lines of ways.txt (L piece dir lane pts), pieces of the list and their neighbors
import sys,numpy as np; TAG,OUT,PL=sys.argv[1:4]; sys.argv=['x']; from street import *
C='C:/Users/mcgee/PSXWork/medians145/cs/out/'; c=City('C:/Users/mcgee/PSXWork/medians145/kit46/Assets/PSXRacing/Resources/charlotte_city.bytes')
I=set(map(int,open(PL).read().split())); nd={x for i in I for x in(c.E[i]['a'],c.E[i]['b'])}; I|={i for i,e in enumerate(c.E) if e['a'] in nd or e['b'] in nd}
W=[l.rstrip('\n').split('\t') for l in open(C+'ways_%s.tsv'%TAG)]; A=np.fromfile(C+'ways_%s.bin'%TAG,dtype='<f4').reshape(-1,4); wid=A[:,3].astype(int); k=np.arange(len(W)); a0=np.searchsorted(wid,k); a1=np.searchsorted(wid,k,'right'); n=0
with open(OUT,'w') as o:
    for i,w in enumerate(W):
        if w[0]=='turn' or int(w[2]) not in I or a1[i]-a0[i]<2: continue
        o.write('L %s %s %s '%(w[2],1 if w[0]=='lane' else w[1],w[4])+' '.join('%.3f,%.3f'%tuple(q) for q in A[a0[i]:a1[i],:2])+'\n'); n+=1
print(TAG,'lanes',n)
