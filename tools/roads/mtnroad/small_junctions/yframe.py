# the frame of a laid piece on any stage: t = OFF + metres along the lap, v = metres right of it (the trace module sets MTN_ST and MTN_YR before it imports this); map metres are always under OFF/2
import os,sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; import strip as ST
from sheets import SHIFT
from scipy.ndimage import gaussian_filter1d
from scipy.spatial import cKDTree
ID=os.environ['MTN_ST']; st=Stage(ID); SHF=SHIFT.get(ID,(-.5,1.5)); OFF=1e5; EXT=int(os.environ.get('MTN_EXT','0'))
if EXT: st.P=np.vstack([st.P,st.P[:40]]); st.y=np.concatenate([st.y,st.y[:40]]); st.n=len(st.P); st.s=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(st.P,axis=0).T))])
st.loop=False; st.L=st.s[-1]; st.eP,st.es=st.P,st.s; NE0=os.environ.get('MTN_NE0')=='1'      # NE0: the piece begins behind the lap's first waypoint (a junction the stage starts in): the line goes on straight behind it
if NE0: _d=st.P[0]-st.P[2]; _d/=np.hypot(*_d); st.eP=np.vstack([st.P[0]+_d*4.*np.arange(30,0,-1)[:,None],st.P]); st.es=np.concatenate([-4.*np.arange(30,0,-1),st.s])
YT=np.arange(*map(float,os.environ['MTN_YR'].split(',')),.5); YL,YN=ST.frame(st,YT); _YK=cKDTree(YL)
def Yf(t,v): t=np.asarray(t,float)-OFF; return np.stack([np.interp(t,YT,YL[:,k])+np.interp(t,YT,YN[:,k])*v for k in (0,1)],-1)
def toY(P):
    P=np.asarray(P,float); d,i=_YK.query(P); q=P-YL[i]; a=np.stack([-YN[i][:,1],YN[i][:,0]],1); return OFF+YT[i]+(q*a).sum(1),(q*YN[i]).sum(1)
