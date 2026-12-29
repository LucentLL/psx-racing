# NC 226A, 5,445 to 5,505 m: the gravel lot on the left with its two mouths (the game had one paved lane). View: 5473 100 75 15
import os; os.environ['MTN_ST']='swa'; os.environ['MTN_YR']='5350,5600'
from jlib import *
A=view(5473,100,75,15); t=Tr(1366,1381); MDIR='jn/sa5460/'; a=auto_lap(5431,5519); t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.3)
L=A((735,495),(772,470),(778,420),(765,370),(735,328),(700,292),(660,262),(615,240),(582,215),(577,198),(610,160),(645,115),(680,80),(720,62),(765,90),(800,125),(828,165),(835,250),(822,310),(830,380),(822,450),(815,500),(835,548),(864,592)); P=A((462,366),(480,312),(515,300),(560,345),(592,398),(628,436))
ARMS={'gravel lot':(-1,L+between(L[-1],L[0],-1)),'gravel apron':(-1,P+between(P[-1],P[0],-1))}; GRAVEL=['gravel lot','gravel apron']; DROP=[5472.9]
t.main(); t.out(globals())
