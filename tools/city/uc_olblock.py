# uc/olblock.py : a charlotte_outlines.bytes as editable blocks. read(f) -> (head 16 bytes, blocks, rest); block: own, org, members, inside, arms [[piece,fromA,s,R,L,half,line]], ring [(x,z)], flag [..], holes [(kind,[..])]; world coordinates
import struct
def read(f):
    b=open(f,'rb').read(); p=20; n0=struct.unpack_from('<i',b,16)[0]; B=[]
    def I():
        nonlocal p; v=struct.unpack_from('<i',b,p)[0]; p+=4; return v
    def P(o):
        nonlocal p; v=struct.unpack_from('<2f',b,p); p+=8; return (v[0]+o[0],v[1]+o[1])
    for _ in range(n0):
        own=I(); o=P((0,0)); m=[I() for _ in range(I())]; ins=[I() for _ in range(I())]; A=[]
        for _ in range(I()):
            e,fa=I(),I(); s=struct.unpack_from('<f',b,p)[0]; p+=4; R=P(o); L=P(o); h=I(); A.append([e,fa,s,R,L,h,P(o)])
        n=I(); ring=[P(o) for _ in range(n)]; fl=[I() for _ in range(n)]; H=[]
        for _ in range(I()): k=I(); H.append((k,[P(o) for _ in range(I())]))
        B.append(dict(own=own,org=o,members=m,inside=ins,arms=A,ring=ring,flag=fl,holes=H))
    return b[:16],B,b[p:]
def write(f,h,B,rest,ne=None,nn=None):
    h=bytearray(h); 
    if ne: struct.pack_into('<ii',h,8,ne,nn)
    o=bytes(h)+struct.pack('<i',len(B)); Q=lambda v,g:struct.pack('<2f',v[0]-g[0],v[1]-g[1])
    for b in B:
        g=b['org']; o+=struct.pack('<i2f',b['own'],*g)+struct.pack('<i%di'%len(b['members']),len(b['members']),*b['members'])+struct.pack('<i%di'%len(b['inside']),len(b['inside']),*b['inside'])+struct.pack('<i',len(b['arms']))
        for e,fa,s,R,L,hf,on in b['arms']: o+=struct.pack('<iif',e,fa,s)+Q(R,g)+Q(L,g)+struct.pack('<i',hf)+Q(on,g)
        o+=struct.pack('<i',len(b['ring']))+b''.join(Q(v,g) for v in b['ring'])+struct.pack('<%di'%len(b['flag']),*b['flag'])+struct.pack('<i',len(b['holes']))
        for k,v in b['holes']: o+=struct.pack('<ii',k,len(v))+b''.join(Q(x,g) for x in v)
    open(f,'wb').write(o+rest)
