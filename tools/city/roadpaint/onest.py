# onest.py BASE NEW OUT TSV STREET [SHIFT.tsv: piece, m] : BASE lane plan with only the pieces of one street taken from NEW (record's profile and set, all rows); the list beside it. Knots (S, left, right) stay those of BASE.
import sys,csv,collections; BA,NE,OUT,TS,ST=sys.argv[1:6]; SH={int(q[0]):float(q[1]) for q in csv.reader(open(sys.argv[6]),delimiter='\t')} if len(sys.argv)>6 else {}; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes,rules
a,b=Lanes(BA),Lanes(NE); I=[i for i,e in enumerate(c.E) if e['name']==ST and not e['link']]; ra,rest=rules(a); rb,_=rules(b); K={0,1,2,4,10,11,12,13,14,15,28}
def split(l,i):
    r=l.r[i]
    if not r or len(r)<3: return None
    h=l.hdr(i); return r[0],r[1],r[2],r[3:8] if r[2]&8 else None,r[h-2:h] if r[2]&32 else b'',r[h:]
ch=[]; S=set()
def moved(kn,m):   # number of knots, spacing, then left, right, S in cm (one knot more at each end): only S moves, so that the through lanes stay where they are when a lane is added on one side
    n,ds=struct.unpack('<Hf',kn[:6]); v=list(struct.unpack('<%dh'%(3*(n+2)),kn[6:])); v[2::3]=[x if x==-32768 else x+round(100*m) for x in v[2::3]]
    return kn[:6]+struct.pack('<%dh'%len(v),*v)
for i in I:
    A,B=split(a,i),split(b,i); RA=sorted(q for q in ra if q[0]==i and q[3] in K); RB=sorted(q for q in rb if q[0]==i and q[3] in K)
    if B is None or (A and A[:2]==B[:2] and A[3]==B[3] and RA==RB): continue
    S.add(i); kn=(A or B)[5]; bare=i in SH and not kn; kn=moved(kn,SH[i]) if i in SH and kn else kn; f=((A or B)[2]&~8)|(B[2]&8); a.r[i]=bytes([B[0],B[1],f])+(B[3] or b'')+(A or B)[4]+kn; ch.append((i,A,B,RB))
    if bare: l0=cum(c.P[i])[-1]; a.put(i,l0,S=[[0.,SH[i]],[l0,SH[i]]])   # no curb stations yet: only the lanes' place
rows=[q for q in ra if not(q[0] in S and q[3] in K)]+[q for q in rb if q[0] in S and q[3] in K]
a.t=b'TRNS'+struct.pack('<i',len(rows))+b''.join(struct.pack('<iBBBff',*q) for q in rows)+rest; a.write(OUT)
z=Lanes(OUT); assert sorted(q for q in rules(z)[0])==sorted(rows); same=all(z.r[i]==Lanes(BA).r[i] for i in range(0)) 
o0=Lanes(BA); assert all(z.r[i]==o0.r[i] for i in range(len(o0.r)) if i not in S)
with open(TS,'w',encoding='utf-8',newline='\n') as f:
    f.write('piece\tS_moved_m\tstreet\tlength_m\tprofile_from\tprofile_to\tset (a>b, b>a, centre, turn only a>b, b>a)\trows of kinds 0 1 2 4 10 28: [traffic byte, side, kind, a0, a1]\tread on the photo\n')
    for i,A,B,RB in ch: f.write('\t'.join(map(str,(i,SH.get(i,0.),ST,round(cum(c.P[i])[-1],1),B[0],B[1],list(B[3]) if B[3] else '',' '.join('[%d,%d,%d,%.1f,%.1f]'%q[1:] for q in RB),' ; '.join('%.0f-%.0f %s'%(u,v,x) for u,v,x,*_ in merge(i)))))+'\n')
print(ST,len(I),'pieces,',len(S),'changed; rows 28:',sum(q[3]==28 for q in rows if q[0] in S),'; in the whole file:',sum(q[3]==28 for q in rows))
# joints with another street
N=collections.defaultdict(list)
for i,e in enumerate(c.E): N[e['a']].append(i); N[e['b']].append(i)
for n,l in N.items():
    x=[i for i in l if i in S]; y=[i for i in l if i not in I]
    if x and y and len(l)==2: print('joint with another street:',n,x,[(j,c.E[j]['name']) for j in y])
