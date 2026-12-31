# uc/place485.py OUT : the freeway place file for the I-485 West lap only (12-30). Base cc/fwplace_all9.bytes (photo edge lines + survey), corrected where the straightened photo (uc/fwstrip.py) shows the yellow line elsewhere
# (northbound where the third lane becomes five, z 7900-8700, up to 11 ft), cut to I-485 between the Wilkinson bridge and Moores Chapel Road, back to today's place at both ends at 2 ft per 100 ft, never on a bridge.
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']
from chainsee import rd,k; from scipy.ndimage import gaussian_filter1d as g1
P=rd('cc/fwplace_all9.bytes'); L=lambda e:float(np.hypot(*np.diff(np.asarray(k.P[e],float),axis=0).T).sum()); O={}
# photo yellow line minus the file (m, + = left) against the meters of the strips fws_b (chain from 1100 on) and fws_a
NB=[(2162,-.27),(2203,-.5),(2243,-.83),(2282,-.9),(2322,-.8),(2342,-.6),(2362,-.35),(2382,-.1),(2402,.3),(2422,.75),(2442,1.55),(2462,2.24),(2482,2.78),(2502,2.96),(2522,3.1),(2542,3.3),(2562,3.44),(2582,3.47),(2602,3.34),(2622,3.18),(2642,2.88),(2662,2.4),(2682,2.05),(2702,1.7),(2722,1.47),(2742,1.2),(2762,.96),(2782,.77),(2802,.53),(2822,.4),(2842,.27),(2875,.15),(2925,0)]
def chain(pc,corr,on,off):   # on, off = (piece, s) where the shift is 0 at the first and at the last end
    s0=0.; at={}
    for e in pc: at[e]=s0; s0+=L(e)
    a=at[on[0]]+on[1]; b=at[off[0]]+off[1]; X=np.arange(0,s0+1,2.5); hw=lambda e:k.E[e][5]*1.8288
    y=np.zeros(len(X)); pi=np.zeros(len(X),int)
    for e in pc: z=(X>=at[e]-1e-6)&(X<=at[e]+L(e)); y[z]=np.interp(X[z]-at[e],P[e,2][:,0],P[e,2][:,1])+hw(e); pi[z]=e   # the yellow line runs through where lanes are added on the right
    if corr: c=np.array(corr); y+=np.interp(X,c[:,0]-CH0,c[:,1],left=0,right=0)
    y=g1(y,3); return at,a,b,X,y,pi,hw
def put(pc,corr,on,off):
    at,a,b,X,y,pi,hw=chain(pc,corr,on,off)
    for e in pc:
        S=np.unique(np.r_[np.arange(0,L(e),5.),L(e)]); v=np.interp(at[e]+S,X,y)-hw(e); g=at[e]+S; lim=np.minimum(np.maximum(0,g-a),np.maximum(0,b-g))/50.   # 1:50
        z=(g>=a-1e-6)&(g<=b+1e-6); v=np.clip(v,-lim,lim)
        if not z.any(): continue
        if not z.all(): S=S[z]; v=v[z]
        if len(S)>1: O[e]=np.c_[S,v]
pos=lambda e,z:float(np.interp(z,*(lambda q,s:(q[:,1],s) if q[-1,1]>q[0,1] else (q[::-1,1],s[::-1]))(np.asarray(k.P[e],float),np.r_[0,np.cumsum(np.hypot(*np.diff(np.asarray(k.P[e],float),axis=0).T))])))
CH0=L(1100)+L(2517)   # the northbound strip began at 1100
put([2527,14790,14791,2514,10026,2526,2506],NB,(2527,5.),(2506,pos(2506,10230.)))
CH0=0.; put([1104,2509,2528,14789],None,(1104,pos(1104,10230.)),(14789,L(14789)-5.))
b=struct.pack('<Iii',0x524D5057,1,len(O))
for e,v in O.items(): b+=struct.pack('<iBH',e,2,len(v))+v.astype('<f4').tobytes()
open(sys.argv[1],'wb').write(b)
for e,v in O.items(): print(e,'lanes',k.E[e][5],'s %.0f-%.0f of %.0f'%(v[0,0],v[-1,0],L(e)),'shift %.2f .. %.2f m, at most %.2f, steepest 1:%.0f'%(v[0,1],v[-1,1],np.abs(v[:,1]).max(),1/max(1e-9,np.abs(np.diff(v[:,1])/np.diff(v[:,0])).max())))
