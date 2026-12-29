# GILLESPIE GAP, 1,348 to 1,432 m: a drive with two legs round a grass triangle on the left (the game: one bent leg), a gravel track on the right that the game has not. View: 1388 70 70 14; the race road off climb/s1390
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='1240,1540'
from jlib import *
V=view(1388,70,70,14); t=Tr(337,358); MDIR='jn/gp1388/'
t.edges([(1340,-3.1),(1440,-3.1)],[(1340,3.26),(1440,3.26)],[(1340,.05),(1440,.05)]); t.CL=[(OFF+1240,-3.7),(OFF+1540,-3.7)]; t.PR=[(OFF+1240,3.75),(OFF+1540,3.75)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
AP=S((1390,-3.5))+V((448,548),(436,580),(402,628),(385,650),(425,680),(458,655),(480,618))+S((1381.5,-3.5))
GR=V((385,650),(370,664),(303,728),(337,762),(375,730),(405,715),(430,712),(470,715),(510,725),(560,740),(600,745),(650,762),(690,782))+S((1360.5,-3.5),(1374.5,-3.5))+V((590,688),(540,694),(490,692),(455,684),(425,680))
TR=S((1381.5,3.5),(1384.5,5.))+V((572,470),(556,430),(540,370),(528,310),(520,240),(515,170),(504,80),(469,80),(475,140),(485,200),(492,250),(480,300),(445,322))+S((1400.5,6.),(1402,3.5))
ARMS={'drive':(-1,c(AP,-1)),'drive goes on':(-1,GR),'gravel track':(1,c(TR,1))}; GRAVEL=['drive goes on','gravel track']
FAR={'drive goes on':V((303,728),(337,762)),'gravel track':V((504,80),(469,80))}
GOES={'drive goes on':('','service',None,3.4,'1390',1),'gravel track':('','service',None,2.6,V((482,20),(478,-40),(470,-100),(462,-160)),1)}; DROP=[1390]
t.main(ygap=[(1200,1600)]); [t.MORE.append(('y',.12,None,S((a,.05),(a+3.15,.05)))) for a in(1359.6,1374.7,1388.1,1401.7,1414.6)]
t.out(globals())
