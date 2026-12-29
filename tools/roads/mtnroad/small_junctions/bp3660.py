# BLUE RIDGE PARKWAY, 3,624 to 3,696 m, just past the viaduct: a pull-out on the left behind a grass island, a stone wall along its outer side. View: 3655 150 112 10
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='3500,3800'
from jlib import *
A=view(3655,150,112,10); t=Tr(905,925); MDIR='jn/bp3660/'; t.edges(*auto(3612,3710,hi=5.6),wide=0.); q=Lots()
K=lap(3621,3626,-4.35,2.5)+A((1105,529),(1085,533),(1060,545),(1030,565),(1000,592),(960,622),(920,650),(880,680),(830,705),(760,728),(700,742),(640,750),(560,752),(480,751),(420,754),(380,764),(330,784))+lap(3694,3699,[(3694,-5.6),(3699,-4.)],2.5)
q.add('pull-out',-1,K,curb=True); q.island(A((550,680),(600,660),(700,625),(800,595),(880,574),(896,578),(880,592),(820,618),(760,640),(660,662),(600,679),(560,687)))
t.main(white=False,ygap=[(3633,3650,'s'),(3677,3692,'s')]); FENCES=[('rail',[tuple(p) for p in off_(sm_(K),-.9)])]; q.out(globals()); t.out(globals())
