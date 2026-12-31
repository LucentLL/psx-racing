# rowsee.py PLAN CITY frame_ids piece kind : rows of a piece in the frame of the chain
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St,eyeroads
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); P=[np.array(p,float)[:,:2] for p in c.P]; RD=type('R',(),{'piece':lambda s,i:([(0,1,0)],[None])})()
r=list(eyeroads.build(c,P,RD,table={'v':dict(ids=[int(v) for v in A[2].split(',')],J=[],slots=[['T',0,0,0,9999,9999,'R']],line=[[0,0],[3,0],[6,0],[9999,0]])})[0].values())[0]
for i in map(int,A[3].split(',')):
    D=collections.defaultdict(list); [D[q[1],q[2]].append((q[4],q[5])) for q in R if q[0]==i and q[3]==int(A[4])]; L=St.cum(P[i])[-1]
    for k,v in sorted(D.items()):
        o=[]
        for s,y in sorted(v)[::max(1,len(v)//14)]: s=min(max(s,0),L); t=np.array(St.tan(P[i],min(max(s,.05),L-.05))); o.append('%.0f:%.2f'%tuple(map(float,r.sy(St.at(P[i],[s])[0]+np.array([-t[1],t[0]])*y))))
        print(i,k,' '.join(o))
