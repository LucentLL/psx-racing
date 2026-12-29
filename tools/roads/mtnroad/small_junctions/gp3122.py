# GILLESPIE GAP, 3,092 to 3,152 m: the wide gravel mouth of a drive on the left. View: 3122 70 70 12; the race road off climb/s3120 (the race line cuts this bend: the real middle lies up to 1 m left of it)
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='2992,3252'
from jlib import *
V=view(3122,70,70,12); t=Tr(773,788); MDIR='jn/gp3122/'
t.edges([(3080,-2.7),(3100,-3.7),(3120,-4.35),(3130,-4.25),(3140,-3.95),(3160,-3.2)],[(3080,3.9),(3100,2.8),(3115,2.5),(3130,2.55),(3145,3.1),(3160,3.6)],[(3080,.6),(3090,.1),(3100,-.6),(3110,-.9),(3130,-1.),(3140,-.7),(3155,-.2),(3163,.2)]); t.CL=[(OFF+2992,-3.5),(OFF+3080,-3.6),(OFF+3100,-4.7),(OFF+3120,-5.3),(OFF+3135,-5.3),(OFF+3160,-4.2),(OFF+3252,-4.)]; t.PR=[(OFF+2992,4.2),(OFF+3080,4.2),(OFF+3100,3.2),(OFF+3130,2.95),(OFF+3160,4.),(OFF+3252,4.)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
LD=S((3133,-4.6))+V((392,335),(372,335),(346,318),(336,270),(332,210),(300,205),(290,250),(286,300),(284,350),(278,430),(272,490))+S((3107,-4.6))
ARMS={'drive':(-1,c(LD,-1))}; GRAVEL=['drive']; FAR={'drive':V((332,210),(300,205))}; GOES={'drive':('','service',None,3.0,'3122.1',1)}; DROP=[3122.1]
t.main(); t.out(globals())
