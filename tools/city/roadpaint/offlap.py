# offlap.py PLAN TODAY_PLAN id .. : pieces off the lap get today's game's lanes back in PLAN: the record byte for byte and all rows (12-30: a lap's plan may only change the lap's own pieces)
import sys; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']
import struct,street as St
l=St.Lanes(A[0]); t=St.Lanes(A[1]); I=set(map(int,A[2:])); R,rest=St.rules(l); T,_=St.rules(t); n=0
for i in sorted(I): n+=l.r[i]!=t.r[i]; l.r[i]=t.r[i]
k=lambda q:sorted(tuple(x if isinstance(x,int) else round(x,2) for x in r) for r in q); d=[i for i in sorted(I) if k([r for r in R if r[0]==i])!=k([r for r in T if r[0]==i])]
R=[r for r in R if r[0] not in I]+[r for r in T if r[0] in I]; l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(A[0]); z=St.Lanes(A[0]); assert len(z.r)==len(l.r)
print('today\'s lanes back on',len(I),'pieces;',n,'records and the rows of',len(d),'pieces were different:',d)
