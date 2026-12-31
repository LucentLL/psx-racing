# uc/offoutlines.py SET_IN SET_OUT DATA TILELIST : only the crossings that touch the lap's tiles keep an outline, only streets that touch them keep curb rows (the others lie on today's lines again)
import sys,json,csv,os,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; from olsplit import split; import streetfile as F
from shapely.geometry import Polygon,box
I_,O,D,TL=sys.argv[1:5]; k=F.Kit(D); tl=[tuple(map(int,l.split(','))) for l in open(TL) if l.strip()]; import shapely; U=shapely.union_all([box(a*256,b*256,a*256+256,b*256+256) for a,b in tl])
b=open(I_+'/charlotte_outlines.bytes','rb').read(); _,_,C=split(b); J=json.load(open(I_+'/outlines145.json')); R=list(csv.DictReader(open(I_+'/rows145.tsv'),delimiter='\t')); p=20; I=lambda:struct.unpack_from('<i',b,p)[0]; B=[]
for _ in range(struct.unpack_from('<i',b,16)[0]):
    a=p; p+=12
    for _ in range(2): n=I(); p+=4+4*n
    na=I(); p+=4+40*na; n=I(); p+=4+12*n; nh=I(); p+=4
    for _ in range(nh): p+=4; n=I(); p+=4+8*n
    B.append(b[a:p])
assert len(B)==len(J); keep=[i for i,j in enumerate(J) if U.intersects(Polygon(j['outline']).buffer(0))]; ids={J[i]['junction'] for i in keep}
cu={e:c for e,c in C.items() if U.intersects(shapely.LineString(k.P[e])) and e!=20375}
os.makedirs(O); o=b[:8]+struct.pack('<iii',len(k.E),len(k.N),len(keep))+b''.join(B[i] for i in keep)+b'CURB'+struct.pack('<i',len(cu))+b''.join(struct.pack('<2i',e,len(cu[e]))+b''.join(struct.pack('<5f',*r) for r in cu[e]) for e in sorted(cu))
open(O+'/charlotte_outlines.bytes','wb').write(o); split(o); json.dump([J[i] for i in keep],open(O+'/outlines145.json','w'))
with open(O+'/rows145.tsv','w',newline='') as f:
    w=csv.DictWriter(f,R[0].keys(),delimiter='\t'); w.writeheader(); w.writerows([r for r in R if int(r['junction']) in ids])
print(len(J),'->',len(keep),'outlines; curb rows on',len(C),'->',len(cu),'streets'); print(struct.unpack_from('<4s4i',b),struct.unpack_from('<4s4i',o))
bad=[(j['junction'],r['piece']) for i in keep for j in [J[i]] for r in j['rows'] if r['s']>F.cum(k.P[r['piece']])[-1]+.1]; print('rows beyond their street:',bad)
