from trace_brock import *
import sidest, strip as ST
_h=sidest.Side('brock',39,'BlowingRock'); _ss=np.arange(-20,200,1.); _Q,_r=ST.frame(_h,_ss)
def H(*p): p=np.array(p,float); P,r=ST.frame(_h,p[:,0]); return P+r*p[:,1:2]
def toH(P):
    o=[]
    for p in np.atleast_2d(P):
        d=p-_Q; k=np.argmin((d**2).sum(1)); t=np.array([-_r[k][1],_r[k][0]]); o.append((_ss[k]+d[k]@t,d[k]@_r[k]))
    return np.round(o,1)
if __name__=='__main__':
    print('split',toH(SPLIT_END).tolist()); print('on',toH(ARMS['highway on']).tolist()); print('med',toH(ISL[-2][1][-40:]).tolist()[:12])
