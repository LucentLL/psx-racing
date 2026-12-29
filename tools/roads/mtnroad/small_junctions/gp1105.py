# GILLESPIE GAP, 1,072 to 1,160 m: a paved drive that leaves the other way (the game: a gravel lane only), the gravel track beside it at its real place, the gravel shoulder and pull-out on the left. View: 1105 110 90 12; the race road off climb/s1105
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='960,1270'
from jlib import *
V=view(1105,110,90,12); t=Tr(268,290); MDIR='jn/gp1105/'
t.edges([(1060,-3.06),(1110,-3.06),(1140,-3.3),(1170,-3.2)],[(1060,3.44),(1090,3.3),(1110,3.2),(1140,3.2),(1170,3.25)],[(1060,.3),(1170,.3)])
t.CL=[(OFF+1000,-3.5),(OFF+1250,-3.6)]; t.PR=[(OFF+1000,3.8),(OFF+1250,3.7)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
PD=S((1096.5,3.5),(1099,5.),(1100.5,7.2))+V((785,566),(830,572),(880,612),(940,677),(1005,745),(1080,830),(1155,925),(1190,900),(1130,825),(1070,755),(1010,690),(960,627),(910,582),(860,540),(810,512),(772,500),(752,470),(715,435))+S((1117.5,5.),(1122,3.5))
GT=V((775,505),(757,450),(735,400),(715,365),(700,320),(690,270),(670,210),(640,150),(610,90),(578,92),(600,130),(630,190),(655,250),(668,295),(680,340),(695,390),(705,430),(735,490))
GL=S((1074,-3.4),(1078,-5.2),(1092,-5.6),(1095.5,-7.1),(1099,-7.3),(1101,-5.2),(1106.5,-5.2),(1109.5,-7.7),(1114,-7.8),(1120,-6.8),(1135,-6.4),(1142,-6.1),(1148,-4.9),(1152,-3.4))
ARMS={'paved drive':(1,c(PD,1)),'gravel track':(1,GT),'gravel shoulder':(-1,c(GL,-1))}; GRAVEL=['gravel track','gravel shoulder']
FAR={'paved drive':V((1155,925),(1190,900)),'gravel track':V((610,90),(578,92))}
GOES={'paved drive':('','service',None,3.4,V((1190,935),(1228,990),(1262,1050),(1290,1110)),0),'gravel track':('','service',None,2.8,'1105.4',1)}; DROP=[1105.4]
t.main(ygap=[(1138.5,1200)]); [t.MORE.append(('y',.12,None,S((a,.3),(a+3.1,.3)))) for a in(1148.7,)]
t.out(globals())
