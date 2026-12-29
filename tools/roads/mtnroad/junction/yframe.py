# the Parkway junction's own frame: station t = lap metre, v = metres right of the lap's line AS READ ON THE PHOTO (the photo lies SHF off the map, so the frame's line is the lap's moved back by it)
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; import strip as ST
from scipy.ndimage import gaussian_filter1d
from scipy.spatial import cKDTree
st=Stage('brock'); SHF=(-.2,.75)
YT=np.arange(3960.,4460.,.5); _P,YN=ST.frame(st,YT); YL=_P-np.array(SHF); _YK=cKDTree(YL)
def Yf(t,v): t=np.asarray(t,float); return np.stack([np.interp(t,YT,YL[:,k])+np.interp(t,YT,YN[:,k])*v for k in (0,1)],-1)
def toY(P):
    P=np.asarray(P,float); d,i=_YK.query(P); q=P-YL[i]; a=np.stack([-YN[i][:,1],YN[i][:,0]],1); return YT[i]+(q*a).sum(1),(q*YN[i]).sum(1)
def ystrip(t0,t1,v0,v1,ppm,src=12):
    tt=np.arange(t1,t0,-1/ppm); vv=np.arange(v0,v1,1/ppm); C=Yf(tt,0.); N=np.stack([np.interp(tt,YT,YN[:,k]) for k in (0,1)],1)
    X=C[:,None,0]+N[:,None,0]*vv[None]+SHF[0]; Z=C[:,None,1]+N[:,None,1]*vv[None]+SHF[1]; return Image.fromarray(ST.sample(st,X,Z,src))
