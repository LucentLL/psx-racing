# joinsee.py PLAN CITY pieceA pieceB .. : the lines (rows 36) at the end of A and at the start of B in the world: sideways step of each, in feet
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); D=collections.defaultdict(lambda:collections.defaultdict(list)); [D[q[0]][q[3],q[1],q[2]].append((q[4],q[5])) for q in R if q[3] in(36,38)]
def W(i,s,y): P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; s=min(max(s,0),L); t=np.array(St.tan(P,min(max(s,.05),L-.05))); return St.at(P,[s])[0]+np.array([-t[1],t[0]])*y,t
for a,b in zip(A[2::2],A[3::2]):
    a,b=int(a),int(b); La=St.cum(np.array(c.P[a],float)[:,:2])[-1]; pa=[(k,W(a,max(v)[0],max(v)[1])) for k,v in D[a].items() if max(v)[0]>La-6]; pb=[(k,W(b,min(v)[0],min(v)[1])) for k,v in D[b].items() if min(v)[0]<6]; print(a,'->',b,'node',c.ab[a],c.ab[b])
    for k,(p,t) in pa:
        n=np.array([-t[1],t[0]]); z=sorted((abs((q-p)@n),(q-p)@n,(q-p)@t,j) for j,(q,_) in pb if j[0]==k[0]); print('   ',k,'(%.1f,%.1f)'%tuple(p),'next:',['%s %.1f ft, %.1f m on'%(j[1:],d/.3048,u) for _,d,u,j in z[:1]])
