# GILLESPIE GAP, 2,664 to 2,728 m: John Sr Drive with the house drive off it, the grass track opposite. View: 2700 70 90 12; the race road off climb/s2700
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='2560,2830'
from jlib import *
V=view(2700,70,90,12); t=Tr(666,682); MDIR='jn/gp2700/'
t.edges([(2660,-3.1),(2700,-3.1),(2715,-3.),(2750,-3.6)],[(2660,3.5),(2700,3.4),(2740,3.),(2760,2.8)],[(2660,.2),(2700,.18),(2730,0.),(2760,-.3)]); t.CL=[(OFF+2560,-4.3),(OFF+2700,-4.3),(OFF+2830,-4.5)]; t.PR=[(OFF+2560,3.9),(OFF+2700,3.8),(OFF+2830,3.3)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
JS=S((2710,-4.))+V((366,440),(345,410),(330,370),(325,330),(330,280),(338,228),(283,215),(279,262),(275,310),(278,370),(290,420),(310,465),(338,500))+S((2699,-4.))
HD=V((284,212),(250,240),(215,272),(180,308),(180,345),(212,345),(225,312),(252,288),(279,268))
GT=S((2700.5,3.6))+V((480,580),(545,560),(610,520),(650,495),(680,520),(620,560),(560,598),(500,625),(452,655))+S((2688,3.7))
ARMS={'John Sr Drive':(-1,c(JS,-1)),'house drive':(-1,HD),'grass track':(1,c(GT,1))}; GRAVEL=list(ARMS)
FAR={'John Sr Drive':V((338,228),(283,215)),'house drive':V((180,345),(212,345)),'grass track':V((650,495),(680,520))}
GOES={'John Sr Drive':('John Sr Drive','service',None,4.4,'2708.7',1),'house drive':('','service',None,2.8,V((197,385),(214,450),(228,515),(218,570)),1),'grass track':('','service',None,3.0,'2694.4',1)}; DROP=[2694.4,2708.7]
t.main(); t.out(globals())
