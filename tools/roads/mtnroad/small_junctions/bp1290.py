# BLUE RIDGE PARKWAY, 1,238 to 1,366 m: Boulder Field Overlook on the right: stone strip, curb and walk. View: 1274 150 112 10
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='1150,1460'
from jlib import *
A=view(1274,150,112,10); t=Tr(308,344); MDIR='jn/bp1290/'; t.edges(*auto_lap(1224,1380),wide=0.); q=Lots()
K=A((945,700),(925,650),(895,590),(865,528),(840,480),(780,420),(700,345),(620,275),(555,215),(520,188),(470,163),(420,135),(360,108),(300,82),(262,66),(225,40))
q.add('overlook',1,K,curb=True,walk=K[4:9]); q.island(A((452,214),(464,211),(540,268),(620,343),(700,418),(760,478),(796,534),(785,543),(748,502),(688,441),(608,366),(530,292)),stone=True)
t.main(white=False,ygap=[(1251,1269,'s'),(1319,1342,'s')]); DROP=[1273.8]; q.out(globals()); t.out(globals())
