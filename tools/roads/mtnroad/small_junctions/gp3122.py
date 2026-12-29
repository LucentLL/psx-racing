# GILLESPIE GAP, 3,072 to 3,152 m: the wide gravel mouth of a drive on the left; on the right, back into the hill, a lane the photo hides under trees: the survey shows its bench cut into the slope at 8 of 9 sections (bench.py), 3 m level (surface not known: gravel is my assumption). View: 3122 70 70 12; the race road off climb/s3120, r/s3075 (the race line cuts this bend: the real middle lies up to 1 m left of it)
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='2972,3252'
from jlib import *
V=view(3122,70,70,12); t=Tr(768,788); MDIR='jn/gp3122/'
t.edges([(3050,-2.),(3060,-2.),(3070,-2.2),(3080,-2.6),(3090,-3.3),(3100,-3.7),(3120,-4.35),(3130,-4.25),(3140,-3.95),(3160,-3.2)],[(3050,4.8),(3060,4.9),(3070,4.6),(3080,4.),(3090,3.3),(3100,2.8),(3115,2.5),(3130,2.55),(3145,3.1),(3160,3.6)],[(3050,1.5),(3060,1.4),(3070,1.2),(3080,.7),(3090,.2),(3100,-.6),(3110,-.9),(3130,-1.),(3140,-.7),(3155,-.2),(3163,.2)]); t.CL=[(OFF+2972,-2.9),(OFF+3060,-2.9),(OFF+3080,-3.6),(OFF+3100,-4.7),(OFF+3120,-5.3),(OFF+3135,-5.3),(OFF+3160,-4.2),(OFF+3252,-4.)]; t.PR=[(OFF+2972,5.3),(OFF+3062,5.3),(OFF+3080,4.4),(OFF+3100,3.2),(OFF+3130,2.95),(OFF+3160,4.),(OFF+3252,4.)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
LD=S((3133,-4.6))+V((392,335),(372,335),(346,318),(336,270),(332,210),(300,205),(290,250),(286,300),(284,350),(278,430),(272,490))+S((3107,-4.6))
LR=S((3113,2.6),(3109,3.6),(3105,4.7),(3101,6.3),(3096.2,8.5),(3092.7,10.),(3089.2,11.5),(3089.2,7.9),(3092.7,6.4),(3096.2,4.9),(3098.2,3.8),(3098.4,2.8))
ARMS={'drive':(-1,c(LD,-1)),'lane':(1,c(LR,1))}; GRAVEL=['drive','lane']; FAR={'drive':V((332,210),(300,205)),'lane':S((3089.2,11.5),(3089.2,7.9))}; GOES={'drive':('','service',None,3.0,'3122.1',1),'lane':('','service',None,3.0,'3108.8',1)}; DROP=[3122.1,3108.8]
t.main(); t.out(globals())
