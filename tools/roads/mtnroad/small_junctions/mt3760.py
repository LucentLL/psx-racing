# MOUNT MITCHELL, 3,688 to 3,856 m: the radio station's gravel road on the left with its wide mouth, and the park office's parking on the right: the striped strip and the two waiting lanes, the drive, the grass island, the row of bays with its walk (the game had one paved lane at each). Views: 3700 80 60 17; 3795 130 97 12
import os; os.environ['MTN_ST']='mtm'; os.environ['MTN_YR']='3600,3950'
from jlib import *
V=view(3700,80,60,17); A=view(3795,130,97,12); t=Tr(922,964); MDIR='jn/mt3760/'; a=auto(3676,3868); RW=[(m,v) for m,v in rel(A((812,1164),(808,1000),(806,850),(808,650),(815,520),(830,390),(855,260),(890,140),(925,45),(945,0)))]; q=Lots()
t.edges([(m,v+.35) for m,v in a[0]],[(m,v-.35) for m,v in a[1] if m<RW[0][0]-4]+RW,a[2],wide=.35)
G=V((676,320),(640,290),(600,272),(560,255),(500,220),(450,185),(400,160),(350,145),(300,143)); H_=V((250,45),(300,40),(360,20),(420,45),(480,75),(540,100),(600,112),(660,118),(716,112))
ARMS={'radio station road':(-1,G+H_+between(H_[-1],G[0],-1))}; FAR={'radio station road':(G[-1],H_[0])}; GRAVEL=['radio station road']; GOES={'radio station road':('Mt Mitchell Radio Station Road','service',None,5.0,'3720.8',1)}; DROP=[3720.8]
K=A((850,1155),(880,1122),(905,1085),(925,1040),(930,980),(931,900),(931,730),(985,728),(1020,722),(1050,706),(1120,640),(1212,570),(1290,500),(1360,430),(1440,352)); M=A((1390,322),(1310,392),(1230,470),(1160,533),(1110,585),(1060,625),(1000,652),(930,660),(950,545),(966,480),(985,400),(1010,280),(1025,190),(1040,130),(990,122),(925,108))
ARMS.update({'office drive and parking':(1,K+M+between(M[-1],K[0],1))}); FAR['office drive and parking']=(K[-1],M[0]); GOES['office drive and parking']=('Commissary Trail','service',None,5.2,'3792.7',0); DROP=[3720.8,3792.7]
q.island(A((875,550),(890,542),(948,546),(932,655),(905,625),(880,590),(871,568)),curb=True); C=A((950,548),(966,482),(985,402),(1010,282),(1025,192),(1040,132)); q.CURBL.append(C); q.WALKC.append(([tuple(p) for p in off_(sm_(C,.8),-1.05)],1.)); q.WALKC.append((A((943,732),(943,870)),.9))
for l in [((970+0,158),(1033,172)),((962,191),(1027,205)),((955,223),(1020,237)),((948,255),(1012,269)),((941,287),(1005,301)),((934,319),(998,333)),((927,351),(991,365)),((921,383),(985,397)),((914,415),(978,429)),((906,447),(970,461)),((900,479),(964,494)),((893,511),(950,522)),((900,479),(893,511)),((915,483),(925,518)),((932,487),(942,520))]: t.MORE.append(('w',.10,None,A(*l)))
for l in [((812,731),(838,731),(834,1050),(828,1065),(821,1060),(812,731)),((838,786),(884,786)),((884,806),(931,806)),((883,786),(881,985))]: t.MORE.append(('w',.12 if len(l)>2 else .3 if l[0][1] in(786,806) and l[1][1]==l[0][1] else .12,None,A(*l)))
for y in range(765,1050,40): t.MORE.append(('w',.12,None,A((815,y+22),(836,y-14))))
t.main(rgap=[(3787,3797)]); q.out(globals()); t.out(globals())

