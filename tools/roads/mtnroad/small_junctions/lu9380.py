# LAKE LURE, 9,343 to 9,423 m above the river: the paved drive on the right that leaves forward and bends back up the hill (the game's mouth lay 5 m too far south, square to the road), the rail over the river bank. The camp's covered bridge at 9,440 m stays as the game has it.
# Views: 9395 90 80 10 (jn/r/b2); 9425 110 90 12 (c1); strip c1s
import os; os.environ['MTN_ST']='lure'; os.environ['MTN_YR']='9240,9530'
from jlib import *
B=view(9395,90,80,10); t=Tr(2341,2361); MDIR='jn/lu9380/'; a=auto(9330,9438); print('auto',[(round(m),round(v,2)) for m,v in a[0]][::3],[(round(m),round(v,2)) for m,v in a[1]][::3])
t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.35); c=lambda P,s: list(P)+between(P[-1],P[0],s)
D=B((480,362),(515,392),(560,400),(610,415),(650,440),(690,462),(720,455),(770,425),(800,395),(830,350),(860,300),(890,258),(899,300),(870,322),(845,362),(815,407),(790,437),(750,472),(712,497),(690,507),(660,492),(630,472),(590,456),(565,457),(552,470))
ARMS={'drive':(1,c(D,1))}; FAR={'drive':(D[11],D[12])}; GOES={'drive':('','service',None,3.6,'9407',0)}; DROP=[9407]; FENCES=[('rail',lap(9346,9392,-5.4))]
t.main(); t.out(globals())
