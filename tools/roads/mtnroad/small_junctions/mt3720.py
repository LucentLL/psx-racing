# MOUNT MITCHELL, 3,690 to 3,752 m: the radio station's gravel road on the left with its wide mouth (the game had a paved lane 14 ft wide). View: 3700 80 60 17
import os; os.environ['MTN_ST']='mtm'; os.environ['MTN_YR']='3600,3850'
from jlib import *
A=view(3700,80,60,17); t=Tr(922,937); MDIR='jn/mt3720/'; a=auto_lap(3676,3756); t.edges([(m,v+.35) for m,v in a[0]],[(m,v-.35) for m,v in a[1]],a[2],wide=.35)
G=A((676,320),(640,290),(600,272),(560,255),(500,220),(450,185),(400,160),(350,145),(300,143)); H_=A((250,45),(300,40),(360,20),(420,45),(480,75),(540,100),(600,112),(660,118),(716,112))
ARMS={'radio station road':(-1,G+H_+between(H_[-1],G[0],-1))}; FAR={'radio station road':(G[-1],H_[0])}; GRAVEL=['radio station road']; GOES={'radio station road':('Mt Mitchell Radio Station Road','service',None,5.0,'3720.8',1)}; DROP=[3720.8]
t.main(); t.out(globals())
