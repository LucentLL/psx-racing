# GILLESPIE GAP, 5,512 to 5,684 m: two lanes, the left one wide through the bend; read off gapj/y1 and y2 (13 px a metre). Map metres or (lap metre, metres right of the lap's line)
import sys; sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/gapj')
import numpy as np
from scipy.ndimage import gaussian_filter1d
from yframe import toY,Yf
MDIR='gapk/mesh/'; NOEND0=False; I0,I1=1378,1421; EASE=24.; T0_,T1_=5501.8,5672.0
K=lambda *p: [(-420+x/13.,1350-y/13.) for x,y in p]; J=lambda *p: [(-345+x/13.,1330-y/13.) for x,y in p]
WR_=J((440,970),(360,915),(280,865),(200,815),(120,765),(60,730),(5,694))+K((920,910),(850,855),(780,795),(720,742),(660,680),(600,612),(540,550),(480,480),(420,410),(360,355),(300,305),(240,255),(180,218),(120,190),(60,172),(0,165))
YE_=J((365,972),(280,920),(200,870),(130,825),(60,780),(5,744))+K((930,970),(860,920),(780,860),(710,800),(650,740),(580,665),(520,603),(460,540),(410,485),(360,430),(310,380),(265,335),(215,295),(165,265),(110,245),(60,228),(0,215))
WL_=J((285,972),(200,920),(130,875),(70,835),(5,798))+K((860,972),(800,930),(740,875),(660,815),(600,760),(540,700),(480,635),(420,570),(360,505),(300,445),(240,390),(180,345),(120,310),(60,285),(0,268))
def tv(P,t0,t1): t,v=toY(np.array(P,float)); k=np.argsort(t); t,v=t[k],v[k]; q=np.arange(t0,t1+.1,4.); m=np.r_[True,np.diff(t)>.05]; return [(float(a),float(b)) for a,b in zip(q,np.interp(q,t[m],v[m]))]
ev=lambda L: list(zip([p[0] for p in L],gaussian_filter1d([p[1] for p in L],1.5,mode='nearest'))); ER=ev(tv(WR_,5490,5690)); EL=ev(tv(WL_,5490,5690)); YV=ev(tv(YE_,5490,5690)); PR=[(t,v+.45) for t,v in ER]; CL=[(t,v-.45) for t,v in EL]
ARMS={'lay-by':(-1,[(-353,1274.6),(-343,1267.6),(-331,1260.9),(-331.8,1259.6),(-335.5,1259.6),(-343,1261.6),(-348,1266.4),(-353.4,1272.4)])}; FAR={}; GOES={}
YEL=[]; WHITE=[]; BAR=[]; CROSS=[]; LADDER=[]; BIKES=[]; WALKL=[]; WALKR=[]; WALKC=[]; OVER=[]; OVERR=[]; GRAVEL=['lay-by']; CURBED=[]; MAP=[]; MASTS=[]; NOCURB=[(5400,5800,-80,80)]
def sm_(L,sig=1.2):
    P=np.array(L,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; u=np.arange(0,d[-1]+.25,.5); Q=np.stack([np.interp(u,d,P[:,k]) for k in(0,1)],1); n=min(int(6*sig),len(Q)-1); X=np.vstack([2*Q[0]-Q[n:0:-1],Q,2*Q[-1]-Q[-2:-n-2:-1]]); return gaussian_filter1d(X,sig*2,axis=0)[n:-n]
def off_(P,o): a=np.gradient(P,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; return P+np.stack([-a[:,1],a[:,0]],1)*o
def ends(P,to):      # at both ends every line runs onto the lap's own
    P=np.array(P); k=np.maximum(np.clip(1-(T1_-P[:,0])/25.,0,1),np.clip(1-(P[:,0]-T0_)/25.,0,1)); k=k*k*(3-2*k); m=(P[:,0]<=T1_)&(P[:,0]>=T0_); P[:,1]+=(to-P[:,1])*k; return P[m]
MORE=[('w',.12,None,[tuple(p) for p in ends(sm_(L),to)]) for L,to in((ER,3.03),(EL,-3.03))]+[('y',.10,None,[tuple(p) for p in off_(ends(sm_(YV),0.),o)]) for o in(-.09,.09)]
FENCES=[('rail',K((880,1010),(840,975),(780,925),(720,872),(650,808),(585,745),(520,680),(455,610),(395,545),(330,480),(270,415),(200,365),(130,328),(60,300),(0,283)))]
OPENG=[]; 
