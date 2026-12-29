# BLUE RIDGE PARKWAY, 5,140 to 5,218 m: the paved side road on the left with its flared mouth (the game had a lane two feet narrower than a car's width on each side). View: 5177 90 67 17
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='5050,5310'
from jlib import *
A=view(5177,90,67,17); t=Tr(1287,1307); MDIR='jn/bp5177/'; t.edges(*auto_lap(5126,5232),wide=0.)
ROAD_=A((560,620),(620,628),(665,652),(710,700),(750,760),(790,830),(818,910),(838,990),(858,1040),(985,985),(960,955),(942,910),(935,840),(945,770),(978,725),(1030,705),(1100,690),(1180,672))
ARMS={'side road':(-1,ROAD_+between(ROAD_[-1],ROAD_[0],-1))}; FAR={'side road':(ROAD_[8],ROAD_[9])}; GOES={'side road':('','residential',None,5.9,'5176.7',0)}; DROP=[5176.7]
t.main(white=False,ygap=[(5150,5188,'s')]); t.pair(A((868,860),(875,910),(890,960),(912,1010))); t.out(globals())
