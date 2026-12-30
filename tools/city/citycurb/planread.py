# planread.py : reads charlotte_laneplan*.bytes ("PLNP" v3): per piece from, to, flags, lane set (or None)
import struct
def read(f):
    b=open(f,'rb').read(); assert b[:4]==b'PLNP'; ver,ne=struct.unpack_from('<2i',b,4); o=12; R=[]
    for e in range(ne):
        fr,to,fl=b[o],b[o+1],b[o+2]; o+=3; st=None
        if fl&8: st=tuple(b[o:o+5]); o+=5
        if fl&32: o+=2
        kn=None
        if fl&1: n,s0=struct.unpack_from('<Hf',b,o); o+=6; kn=(n,s0,o); o+=6*(n+2)
        R.append((fr,to,fl,st,kn))
    return R,b[o:]
if __name__=='__main__':
    import sys,collections; R,t=read(sys.argv[1]); print(len(R),'pieces',sum(r[3] is not None for r in R),'with a lane set of a photograph',t[:4])
