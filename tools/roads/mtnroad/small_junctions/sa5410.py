# NC 226A, 5,337 to 5,505 m: the lane on the right that comes up from the houses by the creek, the gravel road along the creek on the left with its wide mouth, the gravel lot on the left with its two mouths (sa5460, now part of this one), the gravel strip in the bend on the right.
# Views: -575,45 80 60 18 (jn/r/a5370); 5425 110 90 13 (a5430); 5473 100 75 15; strips sa_5380, sa_5440
import os; os.environ['MTN_ST']='swa'; os.environ['MTN_YR']='5270,5600'
from jlib import *
A=view(5473,100,75,15); B=view(5425,110,90,13); C=view((-575,45),80,60,18); t=Tr(1340,1381); MDIR='jn/sa5410/'; a=auto(5326,5519); t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.3)
S_=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
L=A((735,495),(772,470),(778,420),(765,370),(735,328),(700,292),(660,262),(615,240),(582,215),(577,198),(610,160),(645,115),(680,80),(720,62),(765,90),(800,125),(828,165),(835,250),(822,310),(830,380),(822,450),(815,500),(835,548),(864,592)); P=A((462,366),(480,312),(515,300),(560,345),(592,398),(628,436))
W=B((694,545),(688,505),(650,470),(590,432),(520,402),(440,380),(385,362),(420,312),(450,322),(520,348),(580,375),(640,402),(690,428),(745,455),(800,476),(880,484))
R=C((366,120),(410,158),(450,197),(520,240),(600,285),(680,330),(780,392),(755,432),(690,390),(620,350),(560,325),(510,305),(470,305),(450,330),(446,350))
G=S_((5421,4.),(5426,5.5),(5430,6.8),(5434,9.),(5440,10.3),(5444,9.5),(5448,7.6),(5454,7.2),(5460,6.8),(5466,5.4),(5471,3.8))
ARMS={'gravel lot':(-1,L+between(L[-1],L[0],-1)),'gravel apron':(-1,P+between(P[-1],P[0],-1)),'creek road':(-1,c(W,-1)),'lane':(1,c(R,1)),'gravel strip':(1,c(G,1))}; GRAVEL=['gravel lot','gravel apron','creek road','gravel strip']
FAR={'creek road':(W[6],W[7]),'lane':(R[6],R[7])}; GOES={'creek road':('','service',None,4.6,'5452.7',0),'lane':('','service',None,2.9,'5412.1',0)}; DROP=[5472.9,5452.7,5412.1]
t.main(); t.out(globals())
