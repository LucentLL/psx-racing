# zonesout.py PLAN OUT X Z [X Z ..] : takes whole traced places out of the paint plan (charlotte_paintplan.bytes): the connected zones that hold X,Z, with the shapes, lines, lanes, bars and curbs that lie in them.
#   For a place whose streets are drawn from the profile (profile.py): traced lines and profile lines on one road do not meet.
import sys,struct,numpy as np
from shapely.geometry import Polygon,Point
from shapely.ops import unary_union
from shapely.prepared import prep
F,OUT=sys.argv[1:3]; W=[(float(a),float(b)) for a,b in zip(sys.argv[3::2],sys.argv[4::2])]; b=open(F,'rb').read(); o=8; G=[]
for q in range(2):
    n,=struct.unpack_from('<i',b,o); o+=4; L=[]
    for i in range(n): k=b[o]; e=o+2+8*k+24; L.append((b[o:e],np.frombuffer(b,'<f4',2*k,o+2).reshape(-1,2).astype(float))); o=e
    G.append(L)
C=[]
while o<len(b):
    n,=struct.unpack_from('<i',b,o); o+=4; L=[]
    for i in range(n): k,=struct.unpack_from('<i',b,o); e=o+4+8*k; L.append((b[o:e],np.frombuffer(b,'<f4',2*k,o+4).reshape(-1,2).astype(float))); o=e
    C.append(L)
U=unary_union([Polygon(p).convex_hull.buffer(.05) for _,p in G[0] if len(p)>2]); U=[u for u in(U.geoms if hasattr(U,'geoms') else [U]) if any(u.contains(Point(w)) for w in W)]; assert len(U)==len(W),(len(U),'places hold',len(W),'points'); D=prep(unary_union(U).buffer(.3))
def keep(L): return [q for q in L if not D.contains(Point(q[1].mean(0)))]
def keepc(L): return [q for q in L if np.mean([D.contains(Point(p)) for p in q[1]])<.5]
Z=[keep(L) for L in G]; K=[keepc(L) for L in C]; out=b[:8]+b''.join(struct.pack('<i',len(L))+b''.join(q[0] for q in L) for L in Z+K); open(OUT,'wb').write(out)
print('zones, shapes:',[(len(a),len(k)) for a,k in zip(G,Z)],' lines, lanes, bars, curbs:',[(len(a),len(k)) for a,k in zip(C,K)],' m2 out: %.0f'%sum(u.area for u in U))
