# BLUE RIDGE PARKWAY, 335 to 440 m: Pilot Ridge Overlook on the left, a curb and a walk along its outer side, a grass island. View: mapview.py brp <out> 390 110 82 14
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='250,540'
from jlib import *
E=view(390,110,82,14); t=Tr(83,112); MDIR='jn/bp390/'; t.edges(*auto_lap(325,455),wide=0.); q=Lots()
q.add('overlook',-1,E((1158,150),(1150,200),(1140,250),(1130,310),(1122,360),(1112,450),(1100,510),(1080,565),(1050,625),(1010,690),(960,745),(900,795),(840,835),(790,858),(730,880),(670,900),(600,915),(540,930),(490,940)),curb=True,walk=E((1128,345),(1112,450),(1100,510),(1080,565),(1050,625),(1010,690),(960,745),(900,795),(840,835),(790,858),(730,880),(670,900),(640,907)))
q.island(E((975,405),(985,430),(970,470),(950,540),(900,600),(860,650),(800,710),(760,728),(735,715),(735,690),(790,620),(850,550),(910,480)),curb=False)
t.main(white=False,ygap=[(351,366,'s'),(396,414,'s')]); DROP=[360.3]; q.out(globals()); t.out(globals())
