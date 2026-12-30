# addrows.py PLAN OUT "piece,traffic,side,kind,a0,a1;.." : rows added to the trailer of a lane plan
import sys,struct; from street import Lanes,rules
f,o,x=sys.argv[1:4]; l=Lanes(f); R,rest=rules(l); n=len(R)
for q in x.split(';'): a=q.split(','); R.append(tuple(map(int,a[:4]))+tuple(map(float,a[4:6])))
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(o); print(n,'->',len(R))
for q in {int(q.split(',')[0]) for q in x.split(';')}: print(q,[(r[3],round(r[4],1),round(r[5],2)) for r in R if r[0]==q and r[3]!=31])
