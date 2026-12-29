# NC 226A, 7,438 to 7,513 m: Waites Hollifield Road on the left with its flared mouth (the game had it twice, 16 m apart, one of them through a house). View: 7503 110 82 14
import os; os.environ['MTN_ST']='swa'; os.environ['MTN_YR']='7340,7610'
from jlib import *
A=view(7503,110,82,14); t=Tr(1866,1885); MDIR='jn/sa7480/'; a=auto(7424,7526); t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.3)
O=A((500,650),(525,720),(545,790),(575,860),(615,925),(655,970),(700,1000),(750,1018),(850,1027),(930,1040),(985,1062),(1020,1085),(1052,1112)); I=A((590,650),(610,720),(635,800),(665,860),(705,903),(750,922),(800,915),(838,882),(860,835),(862,795))
o=off_(sm_(O,.8),-.3)[8:]; i=off_(sm_(I,.8),.3)[8:]; o=o if np.hypot(*(o[20]-np.array(I[4])))>np.hypot(*(np.array(O[4])-np.array(I[4]))) else off_(sm_(O,.8),.3)[8:]; i=i if np.hypot(*(i[20]-np.array(O[4])))>np.hypot(*(np.array(I[4])-np.array(O[4]))) else off_(sm_(I,.8),-.3)[8:]
o=[tuple(p) for p in o[::3]]; i=[tuple(p) for p in i[::3]]; ARMS={'Waites Hollifield Road':(-1,o+between(o[-1],i[-1],-1)+i[::-1])}; FAR={'Waites Hollifield Road':(o[0],i[0])}; GOES={'Waites Hollifield Road':('Waites Hollifield Road','residential',None,6.4,'7510.7',0)}; DROP=[7495,7510.7]
t.main(lgap=[(7462,7484,'s')]); t.white(O[1:-1]); t.white(I[1:-1]); t.pair(A((568,725),(592,785),(612,832),(650,890),(700,935),(760,962),(820,970),(880,965))); t.out(globals())
