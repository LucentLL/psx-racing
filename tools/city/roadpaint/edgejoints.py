# ej.py : does the pavement's edge of one piece meet the next one's? sideways step at every joint of two pieces of one street, in feet (plan's knots, world places)
import sys; sys.argv=['x']; sys.path[:0]=['.']; import street as St,numpy as np,collections
R4='C:/Users/mcgee/PSXWork/lanes145/uc4/Assets/PSXRacing/Resources/'; c=St.City(R4+'charlotte_city.bytes'); l=St.Lanes(R4+'charlotte_laneplan_read.bytes'); R,_=St.rules(l); I=sorted({q[0] for q in R if q[3]==37}); nd=collections.defaultdict(list)
def end(i,at):   # (point left, point right, direction out of the node) of the piece's end
    P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); K=l.get(i,L); s=0. if at else L; q=K[0 if at else -1]; t=np.array(St.tan(P,min(max(s,.3),L-.3))); n=np.array([-t[1],t[0]]); p=St.at(P,[s])[0]; return p+n*q[1],p-n*q[2],t
for i in I: nd[c.E[i]['a']].append((i,True)); nd[c.E[i]['b']].append((i,False))
O=[]
for n,v in nd.items():
    for a in range(len(v)):
        for b in range(a+1,len(v)):
            (i,ai),(j,aj)=v[a],v[b]
            if c.E[i]['name']!=c.E[j]['name'] or not c.E[i]['name']: continue
            A,B=end(i,ai),end(j,aj); d=float(A[2]@B[2])*(1 if ai!=aj else -1)
            if d<.9: continue
            same=ai!=aj; nn=np.array([-A[2][1],A[2][0]]); L=(B[0]-A[0])@nn if same else (B[1]-A[0])@nn; Q=(B[1]-A[1])@nn if same else (B[0]-A[1])@nn; O.append((max(abs(L),abs(Q)),i,j,round(float(L)/.3048,1),round(float(Q)/.3048,1),tuple(np.round(c.N[n][:2]))))
for o in sorted(O,reverse=True)[:16]: print('%5.1f'%(o[0]/.3048),*o[1:])
print(len(O),'joints')
