# BLUE RIDGE PARKWAY, 3,620 to 3,724 m, between the two viaducts: a pull-out on the left behind a grass island, a stone wall along its outer side that runs on beside the road to the bridge (which begins at 3,733 m, not at 3,704). Views: 3655 150 112 10; 3740 130 97 12
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='3500,3800'
from jlib import *
BRIDGES=[1612,1724,1864,2028,2688,2816,3472,3612,3740,3884,4488,4880,5464,5564,6632,6664]
A=view(3655,150,112,10); B=view(3740,130,97,12); t=Tr(905,932); MDIR='jn/bp3660/'; t.edges(*auto_lap(3612,3737,hi=5.6),wide=0.); q=Lots()
K=lap(3621,3626,-4.35,2.5)+A((1105,529),(1085,533),(1060,545),(1030,565),(1000,592),(960,622),(920,650),(880,680),(830,705),(760,728),(700,742),(640,750),(560,752),(480,751))+B((1500,411),(1400,413),(1340,416),(1290,424),(1230,440),(1170,465),(1110,492),(1060,516),(1010,543))+lap(3721,3726,[(3721,-4.6),(3726,-4.1)],2.5)
q.add('pull-out',-1,K,curb=True); q.island(A((550,680),(600,660),(700,625),(800,595),(880,574),(896,578),(880,592),(820,618),(760,640),(660,662),(600,679),(560,687)))
t.main(white=False,ygap=[(3633,3650,'s'),(3677,3692,'s')]); FENCES=[('rail',[tuple(p) for p in off_(sm_(K),-.9)])]; q.out(globals()); t.out(globals())
