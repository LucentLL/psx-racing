# LITTLE SWITZERLAND, the village by the road and the lower half of the junction at the start, 9,262 to 9,488 m: NC 226A with the lot before the shops, the lot behind them, the lot on the right, the lane at 9,410 m, and the T under the Parkway's
# bridge where it meets the main road. Read off the photo NORTH UP (14 px a metre), map places; along the village the lines keep their distance from the lap (read: white 3.0 m left and 3.5 m right of it, yellow 0.25 m right).
import sys; sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/swj')
import numpy as np
from scipy.ndimage import gaussian_filter1d
from yframe import toY,Yf,st
MDIR='sws/mesh/'; I0,I1=2321,2378; EASE=12.; TRIM=(16.,9.); T0_,T1_=float(st.s[I0]),float(st.s[I1])
f=lambda x0,z1: (lambda *p: [(x0+x/14.,z1-y/14.) for x,y in p]); B=f(1792.63,282.71)
def cam(m): c=st.at(np.array([float(m)]))[0]; return f(c[0]-55,c[1]+42.5)
P6,P7=cam(9300),cam(9365)
def lap(t0,t1,v,h=4.): t=np.arange(t0,t1+.1,h); return [tuple(p) for p in st.at(t)+st.right(t)*v]
WE=B((485,1185),(537,1080),(577,980),(612,865),(632,780),(655,700),(676,630),(700,560),(732,460),(757,380),(777,310),(800,245))
NN=B((893,330),(895,400),(902,465),(917,513),(942,560),(972,603),(1012,647),(1060,687),(1110,712),(1170,742),(1260,797),(1360,857),(1480,930)); SS=B((1428,1016),(1320,952),(1230,903),(1150,863),(1080,823),(1010,794),(950,779),(900,775),(850,782),(800,800),(765,825),(740,855),(724,892),(688,1000),(648,1100),(610,1190))
BODY=[*WE,*NN,*SS]; ISLANDS=[]
# before the white shop and round behind the red one; the apron before the red one; the lot on the right; the lane at 9,410 m
LOTL=lap(9268,9314,-2.)+P7((240,1075),(200,1050),(183,985),(205,895),(245,830),(250,790),(550,440),(490,385),(430,330),(390,295),(262,435),(250,500),(210,560),(195,650),(175,730),(150,800),(122,900),(100,985))+P6((745,345),(770,470),(575,592),(520,640),(430,700),(395,728))
APR=lap(9306,9374,-2.)+P7((815,440),(752,522),(390,922),(330,955),(200,1050),(240,1082))
LOTR=lap(9322,9364,2.)[::-1]+P6((1085,412),(1112,470),(1157,522),(1222,482),(1303,390),(1350,290),(1395,200),(1410,150),(1416,60),(1430,20))
ALP=P7((880,385),(858,378),(868,350),(864,320),(850,290),(816,230),(803,180),(805,100),(806,30),(862,30),(866,100),(882,170),(905,205),(935,215),(985,185),(960,250))
def tv(P,t0,t1,h=2.):
    t,v=toY(np.array(P,float)); k=np.argsort(t,kind='stable'); t,v=t[k],v[k]; m=np.r_[True,np.diff(t)>.05]; q=np.arange(t0,t1+.1,h); return [(float(a),float(b)) for a,b in zip(q,np.interp(q,t[m],v[m]))]
def dens(P,h=.5): P=np.array(P,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; u=np.arange(0,d[-1]+h/2,h); return np.stack([np.interp(u,d,P[:,k]) for k in(0,1)],1)
ta,tb=T0_-6,T1_+6
CL=tv(dens(lap(9240,9432,-3.4)+WE+B((815,200))),ta,tb); PR=tv(dens(lap(9240,9428,3.95)+B((610,1190),(648,1100),(688,1000),(722,895),(752,850),(800,790),(850,705),(885,620),(900,560),(897,500),(893,440),(893,330),(905,250))),ta,tb)
YV=tv(dens(lap(9240,9420,.25)+B((536,1185),(580,1080),(620,985),(662,875),(700,760),(738,650),(772,550),(805,450),(835,350),(850,290),(875,200))),ta,tb)
G5=lambda L: list(zip([p[0] for p in L],gaussian_filter1d([p[1] for p in L],1.5,mode='nearest'))); CL,PR,YV=G5(CL),G5(PR),G5(YV)
EL=[(t,v+.45) for t,v in CL]; ER=[(t,v-.45) for t,v in PR]
ARMS={'NC 226 east':(1,BODY),'lot behind the shops':(1,LOTL),'before the shops':(1,APR),'lot on the right':(1,LOTR),'Alpine Drive':(1,ALP)}; FAR={'NC 226 east':(NN[-1],SS[0]),'Alpine Drive':(ALP[8],ALP[9])}
GOES={'NC 226 east':('NC 226','secondary',None,6.7,'9498.2',0),'Alpine Drive':('Alpine Drive','residential',None,4.2,'9414.7',1)}; DROP=[9331.8,9414.7,9498.2]
YEL=[]; WHITE=[]; BAR=[]; CROSS=[]; LADDER=[]; BIKES=[]; WALKL=[]; WALKR=[]; WALKC=[]; OVER=[]; OVERR=[]; GRAVEL=[]; CURBED=[]; MAP=[]; MASTS=[]; NOCURB=[(1650,2050,50,480)]
def sm_(L,sig=1.2):
    P=np.array(L,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; u=np.arange(0,d[-1]+.25,.5); Q=np.stack([np.interp(u,d,P[:,k]) for k in(0,1)],1); n=min(int(6*sig),len(Q)-1); X=np.vstack([2*Q[0]-Q[n:0:-1],Q,2*Q[-1]-Q[-2:-n-2:-1]]); return gaussian_filter1d(X,sig*2,axis=0)[n:-n]
def off_(P,o): a=np.gradient(P,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; return P+np.stack([-a[:,1],a[:,0]],1)*o
def ends(P,to):      # within 12 m of the piece's two ends the lines of the race road run onto the lap's own
    if to is None: return P
    P=np.array(P); t,v=toY(P); k=np.maximum(np.clip(1-(T1_-t)/12.,0,1),np.clip(1-(t-T0_)/12.,0,1))*(np.abs(v)<8); k=k*k*(3-2*k); to=to+np.interp(t,_lt,_lv); m=(np.abs(v)>=8)|(t<=T1_)&(t>=T0_); Q=np.where(k[:,None]>0,Yf(t,v+(to-v)*k),P); return Q[m]
MORE=[]; _lt,_lv=toY(st.at(np.arange(T0_-4,T1_+4,1.)))      # the lap's own line in this frame
def white(L,da=None,to=None,w=.12): MORE.append(('w',w,da,[tuple(p) for p in ends(sm_(L),to)]))
def pair(L,to=None): P=ends(sm_(L),to); [MORE.append(('y',.10,None,[tuple(p) for p in off_(P,o)])) for o in(-.09,.09)]
FENCES=[('rail',B((655,1105),(695,1010),(728,930),(755,868),(792,822),(832,802),(900,793),(960,800),(1050,836),(1150,885),(1230,928),(1300,966),(1370,1003),(1428,1037))),('rail',P6((20,1040),(150,995),(290,925),(400,862),(500,810),(655,712)))]
white(lap(9250,9422,-3.)+B((493,1185),(545,1080),(585,980),(620,865)),None,-3.03); white(lap(9250,9418,3.5)+B((600,1180),(640,1090),(680,1000),(715,890)),None,3.03)
white(B((716,891),(664,871)),None,None,.45)
white(B((742,600),(752,638),(770,665),(797,692),(828,713),(860,731),(890,748),(930,765),(985,780)),'s')
white(B((985,782),(1060,805),(1140,848),(1220,885),(1320,935),(1430,1000))); white(B((890,300),(883,400),(890,470),(905,520),(930,570),(960,615),(1000,660),(1050,700),(1100,725),(1160,755),(1250,810),(1350,870),(1478,944)),None,3.03)
pair(lap(9250,9420,.25)+B((536,1185),(580,1080),(620,985),(660,880)),0.); pair(B((990,712),(1060,752),(1150,800),(1250,860),(1350,915),(1450,970)))
for q in (P7((685,840),(730,862)),P7((718,808),(745,830)),P7((708,870),(728,880)),P7((505,1060),(550,1090))): MORE.append(('w',.10,None,q))      # what is left of the bays
OPENG=[]
