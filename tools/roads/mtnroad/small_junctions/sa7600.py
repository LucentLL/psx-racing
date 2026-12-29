# NC 226A, 7,540 to 7,679 m, the left bend by the house: the track on the left, the house's wide gravel drive (the game had none), the paved drive that climbs back along the hill, the gravel strip on the right above the rock bank and the short rail after it.
# Views: 7600 110 90 13 (jn/r/a7600); strips sa_7540, sa_7560, sa_7610
import os; os.environ['MTN_ST']='swa'; os.environ['MTN_YR']='7440,7780'
from jlib import *
B=view(7600,110,90,13); t=Tr(1893,1928); MDIR='jn/sa7600/'; a=auto_lap(7527,7692); t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.3)
S_=lambda *q: [tuple((st.at(np.array([float(m)]))+st.right(np.array([float(m)]))*v)[0]) for m,v in q]; c=lambda P,s: list(P)+between(P[-1],P[0],s)
T=B((313,968),(285,952),(240,920),(182,888),(122,853),(62,823),(2,793),(18,757),(78,787),(138,817),(198,852),(255,880),(312,892))
G=B((610,560),(638,520),(652,480),(652,430),(658,405),(716,405),(722,440),(726,480),(737,530),(765,556))
D=B((882,600),(905,570),(925,540),(942,515),(967,495),(1000,480),(1040,468),(1100,466),(1158,478),(1150,514),(1098,503),(1050,506),(1012,520),(988,540),(972,562),(963,590),(962,624))
E=S_((7588,3.4),(7594,4.9),(7598,6.),(7603,7.3),(7610,7.2),(7618,7.),(7626,6.4),(7634,5.5),(7642,4.7),(7652,3.8))
ARMS={'track':(-1,c(T,-1)),'house drive':(-1,c(G,-1)),'hill drive':(-1,c(D,-1)),'gravel strip':(1,c(E,1))}; GRAVEL=['track','house drive','gravel strip']
FAR={'track':(T[6],T[7]),'hill drive':(D[8],D[9])}; GOES={'track':('','service',None,3.,'7585',0),'hill drive':('','service',None,2.9,'7643.1',1)}; DROP=[7585,7643.1]; FENCES=[('rail',lap(7657,7673,4.4))]
t.main(); t.out(globals())
