import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# r9rule.py PLAN CITY : Oakdale's one-way pieces: the lanes stand where the photo has them (rule 16, knots every 5 m), the program's own long shift taper is switched off there
import sys,json; from street import *
P,C=sys.argv[1:3]; l=Lanes(P); c=City(C); M=json.load(open('r9_lanes.json')); ids=[5017,5022,5027,5028,8966,25580]; print('rule added',rule_add(l,ids),'of',ids,'entries',len(rules(l)[0]))
for i in ids:
    Q=c.P[i]; L=cum(Q)[-1]; m=np.array(M[str(i)]); s=np.arange(0,L+.01,1.); S=np.array([(x,off(Q,at(m,[near(m,p)])[0])) for x,p in zip(s,at(Q,s))]); S[abs(S[:,1])<.06,1]=0; S[0,1]=off(Q,m[0]) if abs(off(Q,m[0]))>.06 else 0; S[-1,1]=off(Q,m[-1]) if abs(off(Q,m[-1]))>.06 else 0; l.put(i,L,S,step=5.); print(i,' '.join('%d:%.1f'%tuple(x) for x in S[::5]))
l.write(P)
# Mount Holly-Huntersville Road west of Oakdale (7941, 1,665 m): four lanes in the file, two on the photo (its last 220 m) and by the survey (7 to 9 m of pavement): two lanes; its last 500 m had no survey sides but a widening to four lanes
r=l.r[7941]; assert r[0]==2 and c.E[7941]['prof']==2 and not r[2]&8
L=cum(c.P[7941])[-1]; K=l.get(7941,L); g=lambda j:[(x[0],x[j]) for x in K if x[0]<1130 and x[j]==x[j]]; w=[[1150,3.7],[L,3.7]]; gs=(g(3)+[[1150,0],[L,0]],g(1)+w,g(2)+w)
l.r[7941]=bytes([2,0,r[2]|8,1,1,17,0,0])+r[3:]; l.put(7941,L,*gs)
# the map has two lanes on these one-way pieces, the photo one: from = the map's profile, to = one lane
for i in (5027,*range(8022,8041),8382):
    r=l.r[i]; assert r[0] in(5,6) and r[2]&8 and r[3]==1; p=c.E[i]['prof']; l.r[i]=bytes([p,5 if p!=5 else 255])+r[2:]
l.write(P)
