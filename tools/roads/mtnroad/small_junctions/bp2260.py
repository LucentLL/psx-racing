# BLUE RIDGE PARKWAY, 2,196 to 2,308 m: Rough Ridge Overlook on the right: a wide lot behind a stone strip, curb round it, walk along the back. View: 2289 150 112 10
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='2100,2400'
from jlib import *
A=view(2289,150,112,10); t=Tr(550,578); MDIR='jn/bp2260/'; t.edges(*auto_lap(2180,2320),wide=0.); q=Lots()
K=A((715,535),(740,498),(760,465),(775,430),(780,390),(782,345),(800,312),(835,285),(880,265),(940,243),(1000,222),(1060,205),(1130,190),(1172,183),(1185,205),(1200,230),(1230,255),(1270,280),(1310,290),(1350,292),(1410,290))
q.add('overlook',1,K,curb=True,walk=K[7:14],w=1.4); q.island(A((857,436),(870,426),(950,395),(1050,362),(1130,343),(1190,332),(1199,340),(1190,348),(1130,358),(1050,378),(960,411),(870,447)),stone=True)
t.main(white=False,ygap=[(2222,2237,'s'),(2275,2288,'s')]); DROP=[2289.3]; FENCES=[('rail',lap(2200,2304,-4.6))]; q.out(globals()); t.out(globals())
