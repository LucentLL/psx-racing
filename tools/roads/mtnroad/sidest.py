# a side road's own line as a "stage" for straightened views: side strip i a0 a1 v0 v1 ppm out
import sys
from lib import *; import strip as ST
class Side:
    def __init__(s,pre,i,art):
        j=json.load(open(R+f'Assets/PSXRacing/Art/{art}/{pre}_side.json')); s.pre=pre; s.r=j['roads'][i]; s.P=np.array(s.r['xz']).reshape(-1,2); d=np.hypot(*(np.diff(s.P,axis=0).T)); s.s=np.concatenate([[0],np.cumsum(d)]); s.L=s.s[-1]
        t0=s.P[0]-s.P[2]; t0/=np.linalg.norm(t0); t1=s.P[-1]-s.P[-3]; t1/=np.linalg.norm(t1)
        s.eP=np.vstack([s.P[0]+t0*100,s.P,s.P[-1]+t1*200]); s.es=np.concatenate([[-100],s.s,[s.L+200]])
    def at(s,m): m=np.asarray(m,float); return np.array([np.interp(m,s.es,s.eP[:,0]),np.interp(m,s.es,s.eP[:,1])]).T
if __name__=='__main__':
    st=Side('brock',int(sys.argv[1]),'BlowingRock'); a=[float(x) for x in sys.argv[2:7]]; im=ST.strip(st,*a,6); grid(im,*a,du=10,dv=5).save(sys.argv[7],quality=90); print(im.size,st.L)
