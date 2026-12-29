# MOUNT MITCHELL, 5,496 to 5,564 m: the paved drive on the right to the maintenance house (the game had gravel, 11 ft). View: 5529 90 67 16
import os; os.environ['MTN_ST']='mtm'; os.environ['MTN_YR']='5400,5660'
from jlib import *
A=view(5529,90,67,16); t=Tr(1374,1392); MDIR='jn/mt5529/'; a=auto(5482,5582); t.edges([(m,v+.35) for m,v in a[0]],[(m,v-.35) for m,v in a[1]],a[2],wide=.35)
S_=A((764,748),(772,738),(790,722),(812,708),(870,676),(940,640),(1000,600),(1050,550),(1100,488),(1130,430),(1149,378)); N_=A((1066,395),(1055,440),(1030,485),(990,530),(950,560),(900,580),(850,587),(812,581),(790,568),(778,545))
ARMS={'house drive':(1,S_+N_+between(N_[-1],S_[0],1))}; FAR={'house drive':(S_[-1],N_[0])}; GOES={'house drive':('','service',None,5.2,'5529.4',0)}; DROP=[5529.4]
t.main(ygap=[(5528,5538)],rgap=[(5526,5538)]); t.out(globals())
