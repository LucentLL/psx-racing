# GILLESPIE GAP, 1,580 to 1,684 m: Miracle Drive (gravel, 14 ft) with the gravel apron before the house beside it and the house's track. View: 1643 110 90 12; the race road off climb/s1630
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='1470,1800'
from jlib import *
V=view(1643,110,90,12); t=Tr(395,421); MDIR='jn/gp1630/'
t.edges([(1570,-2.9),(1610,-2.7),(1640,-2.56),(1700,-2.55)],[(1570,3.55),(1580,3.6),(1620,3.88),(1640,3.9),(1680,3.7),(1700,3.65)],[(1570,.42),(1620,.56),(1660,.6),(1700,.6)])
t.CL=[(OFF+a,b) for a,b in((1500,-3.3),(1587,-3.3),(1593,-4.1),(1643,-4.1),(1648,-3.6),(1750,-3.5))]; t.PR=[(OFF+a,b) for a,b in((1500,4.1),(1620,4.35),(1750,4.1))]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
MI=S((1645.5,-3.6))+V((612,572),(590,600),(540,640),(490,680),(430,720),(370,765),(300,810),(331,852),(420,790),(470,755),(520,715),(570,692),(620,682),(655,700),(690,745),(725,800),(740,850),(757,900),(757,945),(800,952),(842,940),(815,962),(780,1010),(745,1055),(775,1078),(802,1032),(850,985),(900,952),(935,915))+S((1601,-6.),(1596,-5.),(1589.5,-3.5))
ARMS={'Miracle Drive':(-1,c(MI,-1)),'house track':(-1,c(MI,-1))}; GRAVEL=['Miracle Drive','house track']
FAR={'Miracle Drive':V((300,810),(331,852)),'house track':V((745,1055),(775,1078))}
GOES={'Miracle Drive':('Miracle Drive','residential',None,4.4,'1642.9',1),'house track':('','service',None,3.,V((745,1085),(715,1130),(690,1180),(660,1225)),1)}; DROP=[1642.9]
t.main(ygap=[(1500,1760)]); [t.MORE.append(('y',.12,None,S((a,.56),(a+3.15,.56)))) for a in(1591.,1603.2,1618.1,1630.3,1645.,1659.,1672.1)]
t.out(globals())
