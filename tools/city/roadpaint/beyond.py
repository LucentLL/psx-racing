# beyond.py : GROUND's pieces whose lanes run past the surveyed curb: is the count sure, and how wide is a lane if the lanes share the room between the curbs
import sys,csv,glob,numpy as np,collections
G=[r for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/kit46/lanes_beyond_curb.tsv',encoding='utf-8'),delimiter='\t')]
sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes
A,B=Lanes('lp40_k.bytes'),Lanes('tmp/lpten_k3e.bytes'); S=collections.defaultdict(list)
for f in sorted(glob.glob('C:/Users/mcgee/PSXWork/ground/j145/cc/raw_ten3e_?.npz')):
    z=np.load(f)['arr_0']
    for q in z: S[int(q[0])].append(q)
import paintzones as PZ
from street import tan
def ZIN(i,m):
    P=np.array(c.P[i]); L=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; p=np.array([np.interp(m,L,P[:,0]),np.interp(m,L,P[:,1])]); 
    for z,v in PZ.ZONES.items():
        o,d,n=PZ.frame(z); u,w=(p-o)@d,(p-o)@n
        for poly in v['road']:
            for (u0,a0,b0),(u1,a1,b1) in zip(poly,poly[1:]):
                if min(u0,u1)<=u<=max(u0,u1) and u0!=u1:
                    f=(u-u0)/(u1-u0)
                    if a0+f*(a1-a0)-1<=w<=b0+f*(b1-b0)+1: return True
    return False
print('columns',z.shape,z[0].round(2))
for r in G:
    i=int(r['piece']); s0,s1=float(r['s0']),float(r['s1']); q=np.array(S.get(i) or np.zeros((0,8))); q=q[(q[:,1]>=s0-3)&(q[:,1]<=s1+3)] if len(q) else q
    w=np.nanmedian(q[:,4]+q[:,5])/.3048 if len(q) else float('nan'); st=[]
    for a,b,x,g,n,f in merge(i):
        if min(b,s1)-max(a,s0)<8 or x=='J': continue
        m=[z for z in M[i] if min(z[1],b)-max(z[0],a)>.6*(b-a)]; ov=[z for z in BL[i] if min(z[1],b)-max(z[0],a)>.5*min(b-a,z[1]-z[0]) and z[4]]
        k=len(x.split()); st.append('%d-%d %s [%s%s] %.1f ft a lane'%(a,b,x,m[0][2] if m else '-',' blind %s/%s'%(ov[0][2],ov[0][3]) if ov else '',w/max(1,k)))
    n=sum(eval(r['lane_set'])[:2])+(1 if eval(r['lane_set'])[2]&15==2 else 0); mid=c.P[i][len(c.P[i])//2]; m_=(s0+s1)/2; zone=ZIN(i,m_); per=w/max(1,n)
    print(r['street'][:14],i,r['side'],'over',r['lanes_beyond_curb_ft'],'set',n,'new' if A.r[i]!=B.r[i] else 'today','%d-%d'%(s0,s1),'road %.0f ft = %.1f a lane'%(w,per),'TRACED PLACE' if zone else '','|',' ; '.join(st)[:230])
