# Little Switzerland's start junction: the lap is a loop and runs over itself here, so it is laid out as one open line, its first 40 waypoints once more behind the last; t = metres along it, v = metres right of it
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; import strip as ST
from scipy.ndimage import gaussian_filter1d
from scipy.spatial import cKDTree
st=Stage('swiss'); SHF=(-.49,1.57); NW=st.n
st.P=np.vstack([st.P,st.P[:40]]); st.y=np.concatenate([st.y,st.y[:40]]); st.n=len(st.P); st.s=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(st.P,axis=0).T))]); st.loop=False; st.L=st.s[-1]; st.eP,st.es=st.P,st.s
import os; YT=np.arange(*map(float,os.environ.get('MTN_YR','9230,9720').split(',')),.5); _P,YN=ST.frame(st,YT); YL=_P-np.array(SHF); _YK=cKDTree(YL)
def Yf(t,v): t=np.asarray(t,float); return np.stack([np.interp(t,YT,YL[:,k])+np.interp(t,YT,YN[:,k])*v for k in (0,1)],-1)
def toY(P):
    P=np.asarray(P,float); d,i=_YK.query(P); q=P-YL[i]; a=np.stack([-YN[i][:,1],YN[i][:,0]],1); return YT[i]+(q*a).sum(1),(q*YN[i]).sum(1)
