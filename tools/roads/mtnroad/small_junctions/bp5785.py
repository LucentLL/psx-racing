# BLUE RIDGE PARKWAY, 5,716 to 5,838 m: Stack Rock parking area on the left: a grass island with a curb, the lane behind it and the row of bays. View: 5790 150 112 10
import os; os.environ['MTN_ST']='brp'; os.environ['MTN_YR']='5620,5940'
from jlib import *
A=view(5790,150,112,10); t=Tr(1432,1463); MDIR='jn/bp5785/'; t.edges(*auto_lap(5704,5852),wide=0.); q=Lots()
K=A((1375,405),(1340,445),(1305,498),(1282,555),(1264,600),(1252,640),(1258,695),(1274,757),(1100,792),(960,827),(836,850),(820,800),(803,762),(775,738),(740,700),(700,655),(660,625),(620,605),(560,588),(500,572))
q.add('parking area',-1,K,curb=True); q.island(A((826,628),(835,610),(860,602),(950,594),(1030,575),(1090,560),(1115,559),(1131,575),(1133,595),(1115,625),(1070,650),(1000,665),(920,672),(870,668),(838,650)))
t.main(white=False,ygap=[(5737,5757,'s'),(5793,5806,'s')]); DROP=[5798.8]; [t.MORE.append(('w',.10,None,A((x,y),(x+14,y+58)))) for x,y in [(830+36*k,768-6.1*k) for k in range(1,12)]]; q.out(globals()); t.out(globals())
