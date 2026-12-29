# the junction at the start of Gillespie Gap (NC 226 and the road from the left): station t = lap metre (0 = the first waypoint; the line goes on straight behind it), v = metres right of the lap's line as read on the photo
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; import strip as ST
from scipy.ndimage import gaussian_filter1d
from scipy.spatial import cKDTree
st=Stage('gap'); SHF=(-.69,1.30)
_d=st.P[0]-st.P[2]; _d/=np.hypot(*_d); _n=30; st.eP=np.vstack([st.P[0]+_d*4.*np.arange(_n,0,-1)[:,None],st.P]); st.es=np.concatenate([-4.*np.arange(_n,0,-1),st.s])      # behind the first waypoint: straight on
import os; YT=np.arange(*map(float,os.environ.get('MTN_YR','-100,260').split(',')),.5); _P,YN=ST.frame(st,YT); YL=_P-np.array(SHF); _YK=cKDTree(YL)
def Yf(t,v): t=np.asarray(t,float); return np.stack([np.interp(t,YT,YL[:,k])+np.interp(t,YT,YN[:,k])*v for k in (0,1)],-1)
def toY(P):
    P=np.asarray(P,float); d,i=_YK.query(P); q=P-YL[i]; a=np.stack([-YN[i][:,1],YN[i][:,0]],1); return YT[i]+(q*a).sum(1),(q*YN[i]).sum(1)
