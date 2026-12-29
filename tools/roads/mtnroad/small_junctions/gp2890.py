# GILLESPIE GAP, 2,856 to 2,916 m: the gravel drive on the left, the gravel track on the right that the game has not. View: 2895 80 80 12; the race road off climb/s2890
import os; os.environ['MTN_ST']='gap'; os.environ['MTN_YR']='2756,3016'
from jlib import *
V=view(2895,80,80,12); t=Tr(714,729); MDIR='jn/gp2890/'
t.edges([(2850,-2.5),(2880,-3.),(2900,-3.65),(2925,-3.85)],[(2850,4.3),(2870,3.95),(2880,3.55),(2900,3.05),(2925,3.05)],[(2850,.9),(2860,.75),(2870,.5),(2880,.2),(2900,-.15),(2925,-.45)]); t.CL=[(OFF+2756,-3.5),(OFF+2860,-3.6),(OFF+2880,-4.1),(OFF+2900,-4.7),(OFF+3016,-4.7)]; t.PR=[(OFF+2756,4.7),(OFF+2850,4.7),(OFF+2880,4.),(OFF+2900,3.5),(OFF+3016,3.5)]
S=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
LD=S((2886,-3.6),(2884.5,-4.6))+V((412,598),(385,580),(355,545),(320,490),(280,430),(252,370),(238,310),(208,320),(222,390),(240,455),(265,520),(300,580),(340,630),(390,675))+S((2873,-5.),(2869.5,-3.5))
RT=S((2901,3.3),(2901.5,4.6))+V((575,425),(615,455),(650,490),(700,520),(735,560),(705,590),(665,540),(620,512),(575,512))+S((2892,5.),(2890,3.4))
ARMS={'house drive':(-1,c(LD,-1)),'gravel track':(1,c(RT,1))}; GRAVEL=list(ARMS)
FAR={'house drive':V((238,310),(208,320)),'gravel track':V((735,560),(705,590))}
GOES={'house drive':('','service',None,3.0,'2880',1),'gravel track':('','service',None,2.8,V((755,620),(790,675),(830,722),(885,755),(950,775)),1)}; DROP=[2880]
t.main(); t.out(globals())
