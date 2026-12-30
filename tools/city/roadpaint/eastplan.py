import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# eastplan.py BASE NEW OUT TSV : Eastway Drive as read on the photo: one-way pieces from the set script (NEW), two-way pieces and exceptions by name below; everything else stays BASE
import sys; BA,NE,OUT,TS=sys.argv[1:5]; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes,rules
a,b=Lanes(BA),Lanes(NE); ra,rest=rules(a); rb,_=rules(b); K={0,1,2,4,10,11,12,13,14,15,28}; ST='Eastway Drive'; F0=[(0,2,2,0.,0.),(1,2,2,0.,0.)]
O0=(0,0,28,0.,0.)   # every lane is there right from the joint
ADD={16668:[O0,(0,0,28,41.,41.)],15421:[O0],15423:[O0],16604:[O0],14414:[O0],18899:[O0]}   # rows on top
REPL={15385:([(0,0,4,0.,8.)],[(0,0,4,0.,17.)]),15422:([(1,0,4,0.,12.)],[(1,0,4,0.,12.)]),16876:([(1,0,4,0.,85.)],[(1,0,4,0.,67.)])}

SKIP={16602}   # MEDIANS' rows stand
OW={2307:(4,0,0,0,0),14413:(4,0,0,0,0),1142:(3,0,0,0,0),15282:(4,0,0,0,0),18899:(4,0,0,0,0)}
TWP={2:0,3:1,4:2,5:3,6:4,7:20}; L=lambda i:round(cum(c.P[i])[-1],1)
TW={5649:((3,2,1,1,0),F0+[O0,(0,0,0,0.,52.)]),16669:((3,2,1,1,0),F0+[O0,(0,0,0,0.,16.)]),8475:((4,2,1,1,0),F0),8474:((4,2,1,1,0),F0+[(0,0,0,0.,35.)]),15652:((3,2,1,1,0),F0),
    4906:((2,3,1,0,7),F0),5275:((2,3,1,0,7),F0),4907:((2,3,1,0,7),[(0,2,2,0.,10.),(1,2,2,0.,0.),(1,0,0,0.,28.)]),20559:((2,3,1,0,1),F0+[(1,0,0,0.,12.)]),
    8478:((2,3,1,0,1),F0+[(1,0,0,0.,23.)]),15386:((2,3,1,0,1),F0+[(1,0,0,0.,20.)]),
    15672:((3,2,18,4,0),F0+[(0,0,4,0.,5.),(1,0,4,0.,9.),(0,0,0,0.,7.),(0,1,0,0.,18.),(1,1,28,0.,8.)])}   # both left bays in the middle strip, right turn lane from 8 m on
def split(l,i):
    r=l.r[i]
    if not r or len(r)<3: return None
    h=l.hdr(i); return r[0],r[1],r[2],r[3:8] if r[2]&8 else None,r[h-2:h] if r[2]&32 else b'',r[h:]
ch=[]; S={}; SH=Lanes('C:/Users/mcgee/AppData/Local/Temp/claude/be91fcb74e64226b/40ca151a-c5be-4aaa-9ea2-b8dd0e7c98a9/scratchpad/pc144/bakedata/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'); rs,_=rules(SH)
for i in (15391,): a.r[i]=SH.r[i]; S[i]=[q for q in rs if q[0]==i and q[3] in K]; ch.append((i,'as in today\'s game'))
def put(i,pn,w,rows,why):
    A=split(a,i); frm=A[0] if A and A[0]!=255 else c.E[i]['prof']; f=((A[2] if A else 0)|8); a.r[i]=bytes([frm,pn if pn!=frm else 255,f])+bytes(w)+(A[4] if A else b'')+(A[5] if A else b''); S[i]=[(i,)+tuple(q) for q in rows]; ch.append((i,why))
for e in c.E:
    i=e['i']
    if e['name']!=ST or e['link'] or i in SKIP: continue
    if i in OW: w=OW[i]; put(i,{3:7,4:8,5:21}[w[0]],w,[q[1:] for q in ra if q[0]==i and q[3] in K and q[3]!=28],'four lanes'); continue
    if i in TW: w,rw=TW[i]; put(i,TWP[w[0]+w[1]+(w[2]>=2)],w,rw,'two-way'); continue
    if not e['oneway']: continue
    A,B=split(a,i),split(b,i); RA=sorted(q for q in ra if q[0]==i and q[3] in K); RB=sorted(q for q in rb if q[0]==i and q[3] in K)
    if B is None or (A and A[:2]==B[:2] and A[3]==B[3] and RA==RB): continue
    f=((A or B)[2]&~8)|(B[2]&8); a.r[i]=bytes([B[0],B[1],f])+(B[3] or b'')+(A or B)[4]+(A or B)[5]; S[i]=RB; ch.append((i,'one-way'))
for i,x in ADD.items():
    if i not in S: S[i]=[q for q in ra if q[0]==i and q[3] in K]; ch.append((i,'open to the joint'))
    S[i]+=[(i,)+q for q in x]
for i,(x,y) in REPL.items(): S[i]=[q for q in ra if q[0]==i and q[3] in K and tuple(q[1:4])!=x[0][:3]]+[(i,)+q for q in y]; ch.append((i,'bay longer'))
S[16876]=[q for q in S[16876] if q[3]!=11]   # a missing middle lane the photo does not show (MEDIANS 12-29)
for i in (15421,8475,8474): q=bytearray(a.r[i]); q[6]=3; a.r[i]=bytes(q)   # two rows of left turns: only two lanes go on behind the crossing
rows=[q for q in ra if not(q[0] in S and q[3] in K)]+[q for i in S for q in S[i]]
a.t=b'TRNS'+struct.pack('<i',len(rows))+b''.join(struct.pack('<iBBBff',*q) for q in rows)+rest; a.write(OUT); z=Lanes(OUT); o0=Lanes(BA); assert all(z.r[i]==o0.r[i] for i in range(len(o0.r)) if i not in S)
with open(TS,'w',encoding='utf-8',newline='\n') as f:
    f.write('piece\tlength_m\tdirection\tprofile_from\tprofile_to\tset (a>b, b>a, centre, turn only a>b, b>a)\trows of kinds 0 1 2 4 10 28: [traffic byte, side, kind, a0, a1]\tread on the photo\n')
    for i,why in ch: r=z.r[i]; f.write('\t'.join(map(str,(i,L(i),why,r[0],r[1],list(r[3:8]) if r[2]&8 else '',' '.join('[%d,%d,%d,%.1f,%.1f]'%q[1:] for q in S[i]),' ; '.join('%.0f-%.0f %s'%(u,v,x) for u,v,x,*_ in merge(i)))))+'\n')
print(len([e for e in c.E if e['name']==ST and not e['link']]),'pieces of the street,',len(ch),'changed against the base')
