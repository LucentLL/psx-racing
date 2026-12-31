# uc/todaycity.py : the street file the game reads today, with the same reader as streetfile.Kit (only the city part)
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
TODAY='C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_city.bytes'
class T: pass
def city(p=TODAY):
    t=T(); b=open(p,'rb').read(); ns=struct.unpack_from('<Iii',b,0)[2]; S={}
    for i in range(ns): n,o,l=struct.unpack_from('<4sii',b,12+12*i); S[n]=b[o:o+l]
    t.S=S; nn,=struct.unpack_from('<i',S[b'NODE'],0); ne,=struct.unpack_from('<i',S[b'EDGE'],0); t.N=[list(struct.unpack_from('<ffB',S[b'NODE'],4+9*i)) for i in range(nn)]; t.E=[list(struct.unpack_from('<iiiBBBbfffBIH',S[b'EDGE'],4+35*i)) for i in range(ne)]; t.P=[]; p_=4
    for e in t.E: t.P.append(np.frombuffer(S[b'PNTS'],'<f4',2*e[12],p_).reshape(-1,2).astype(float)); p_+=8*e[12]
    t.LS=[S[b'LSET'][4+8*i:12+8*i] for i in range(ne)]; F.Kit.read_h(t); F.Kit.read_names(t); return t
