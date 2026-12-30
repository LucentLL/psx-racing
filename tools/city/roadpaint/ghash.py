import struct,zlib,math,sys
def ghash(E,n=None):
    n=len(E) if n is None else n; o=[struct.pack('<I',n)]
    for e in E[:n]:
        l=0.; P=e['pts']
        for a,b in zip(P,P[1:]): dx=b[0]-a[0]; dz=b[1]-a[1]; l+=math.sqrt(dx*dx+dz*dz)
        o.append(struct.pack('<iiI',e['a'],e['b'],int(math.floor(l*100+.5))))
    return zlib.crc32(b''.join(o))&0xffffffff
if __name__=='__main__':
    f=sys.argv[1:]; import os; sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); import lanes_census as LC
    for x in f: E=LC.read_city(x)[1]; print(x[-40:],len(E),'%08x %08x'%(ghash(E),ghash(E,25560)))
