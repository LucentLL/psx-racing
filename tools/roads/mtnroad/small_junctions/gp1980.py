# GILLESPIE GAP, 1,872 to 2,096 m: a drive over a creek bridge, a gravel drive round the lawn on the right, a house lot, a gravel track up the right bank, a drive under trees, a second creek bridge with its long apron.
# Views: 2005 110 110 12 | xa -108,-1386 44 40 20 | xb -138,-1350 60 50 16 | xd -30,-1430 50 40 16; the race road off climb/s1900, s2030. The yellow: solid for the lap's lane, dashed for the other to 2,071 m, solid both after
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='1770,2200'
from jlib import *
V=view(2005,110,110,12); A=view((-108.,-1386.),44,40,20); B=view((-138.,-1350.),60,50,16); D=view((-30.,-1430.),50,40,16); t=Tr(468,524); MDIR='jn/gp1980/'
Y=[(1860,.62),(1960,.55),(2000,.4),(2040,.2),(2060,.15),(2100,.45)]
t.edges([(1860,-2.8),(1900,-2.6),(1960,-2.6),(2000,-2.75),(2050,-2.9),(2100,-2.75)],[(1860,3.76),(1950,3.85),(1965,3.65),(2030,3.35),(2060,3.2),(2100,3.5)],Y); t.CL=[(OFF+1770,-3.3),(OFF+2200,-3.3)]; t.PR=[(OFF+1770,4.2),(OFF+1950,4.2),(OFF+2030,3.85),(OFF+2060,3.7),(OFF+2200,3.9)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
B1=S((1896.5,-3.),(1897.3,-5.2),(1898,-7.2),(1893.8,-7.2),(1892.5,-5.),(1889.5,-3.))
G1=S((1962,3.9))+D((198,348),(233,305),(290,270),(340,256),(400,256),(460,278),(485,294),(476,322),(420,300),(370,298),(325,316),(284,352),(258,390))+S((1956,3.9))
H1=S((2004,-3.))+V((628,715),(612,755),(575,800),(562,832),(600,860),(650,872),(682,862),(650,815),(640,790),(655,768),(690,762),(715,772))+S((1995.5,-3.))
T1=S((1987,3.7))+V((838,745),(815,700),(790,655),(765,600),(735,550),(700,490),(668,425),(632,440),(665,505),(700,560),(722,610),(728,640))+S((2003,3.7))
D1=S((2028.5,-3.))+A((680,455),(640,468),(560,476),(420,478),(300,474),(200,466),(200,540),(330,535),(480,528),(640,535),(760,565))+S((2019.5,-3.))
B2=S((2080.5,-3.))+B((612,350),(590,400),(555,440),(530,452),(545,522),(625,522),(670,545),(720,600),(790,680))+S((2047,-3.))
ARMS={'drive to the bridge':(-1,c(B1,-1)),'drive round the lawn':(1,c(G1,1)),'house lot':(-1,c(H1,-1)),'gravel track':(1,c(T1,1)),'drive under the trees':(-1,c(D1,-1)),'second bridge':(-1,c(B2,-1))}; GRAVEL=['drive to the bridge','drive round the lawn','house lot','gravel track','drive under the trees']
FAR={'drive to the bridge':S((1898,-7.2),(1893.8,-7.2)),'drive round the lawn':D((485,294),(476,322)),'gravel track':V((668,425),(632,440)),'drive under the trees':A((200,466),(200,540)),'second bridge':B((530,452),(545,522))}
GOES={'drive to the bridge':('','service',None,3.6,'1899.3',1),'drive round the lawn':('','service',None,2.6,D((560,316),(640,334),(720,356),(790,384)),1),'gravel track':('','service',None,3.0,'1986.3',1),'drive under the trees':('','service',None,3.4,'2024.4',1),'second bridge':('','service',None,4.0,'2070.9',0)}; DROP=[1899.3,1986.3,2024.4,2070.9]
y=lambda m: float(np.interp(m,*np.array(Y).T)); t.main(ygap=[(1700,2071)]); t.MORE.append(('y',.10,None,lap(1868,2071,[(a,b+.1) for a,b in Y])))
[t.MORE.append(('y',.10,None,S((a,y(a)-.1),(a+3.1,y(a+3.1)-.1)))) for a in(1874.4,1887.9,1901.9,1914.7,1928.5,1941.6,1955.9,1969.8,1982.5,1996.,2010.8,2024.8,2038.6,2050.4,2063.9)]
t.out(globals())
