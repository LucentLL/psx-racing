# uc/turnends.py DATA node,r .. : a round turnaround (section TURN of the street file) at the named street ends; 9 bytes each: node, kind, radius in m; sorted by node
import sys,struct; sys.path[:0]=['uc','.']; import streetfile as F
D=sys.argv[1]; fn=D+'/'+F.R+'charlotte_city.bytes'; k=F.Kit(D); b=k.S[b'TURN']; n,=struct.unpack_from('<i',b,0); assert len(b)==4+9*n; T=[struct.unpack_from('<iBf',b,4+9*i) for i in range(n)]; print(n,'before; kinds',sorted({t[1] for t in T}),'radii',sorted({round(t[2],1) for t in T}))
for a in sys.argv[2:]:
    v,r=a.split(','); v=int(v); assert not [t for t in T if t[0]==v] and sum(v in e[:2] for e in k.E)==1,v; T.append((v,T[0][1],float(r)))
T.sort(); s=struct.pack('<i',len(T))+b''.join(struct.pack('<iBf',*t) for t in T); o=open(fn,'rb').read(); mg,ver,ns=struct.unpack_from('<Iii',o,0); R=[list(struct.unpack_from('<4sii',o,12+12*i)) for i in range(ns)]; i=[r[0] for r in R].index(b'TURN'); p,l=R[i][1:]; d=len(s)-l
pad=(-d)%4; assert o[p:p+l]==b
nb=o[:p]+s+o[p+l:]; nb=bytearray(nb)
for j,r in enumerate(R):
    if j==i: r[2]=len(s)
    elif r[1]>p: r[1]+=d
    struct.pack_into('<4sii',nb,12+12*j,*r)
open(fn,'wb').write(nb); K=F.Kit(D); print('after',struct.unpack_from('<i',K.S[b'TURN'],0)[0],'| other sections the same',all(K.S[t]==k.S[t] for t in k.S if t!=b'TURN'),'| offsets of 4:',{r[1]%4 for r in R},{struct.unpack_from('<4sii',o,12+12*j)[1]%4 for j in range(ns)})
