import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# ln20.py IN CITY OUT : lane sets and openings of the next ten places as photographed; the widths (left, right) stay MEDIANS'
import sys; IN,CT,OUT=sys.argv[1:4]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(IN); c=City(CT)
def sset(i,frm,to,n):
    r=l.r[i]; p=l.hdr(i); assert r[0]==frm,(i,r[0]); off=r[p-2:p] if r[2]&32 else b''
    l.r[i]=bytes([frm,to if to!=frm else 255,r[2]|8])+bytes(n)+off+r[p:]
def knots(i,S=0.): L=cum(c.P[i])[-1]; assert not l.r[i][2]&1; l.put(i,L,[[0,S],[L,S]],None,None,step=10. if L>12 else 2.)
R,rest=rules(l)
def rset(i,kinds,new,end=None):   # the rules of these kinds at this piece (and end) give way to the new ones (end, side, kind, a0, a1)
    global R; R=[r for r in R if not (r[0]==i and r[3] in kinds and (end is None or r[1]==end))]+[(i,e,s,k,a,b) for e,s,k,a,b in new]
def F(i): return 0
sset(967,0,0,[1,1,17,0,0]); rset(967,(11,2),[(0,2,2,0.,0.),(1,2,2,0.,0.)])
sset(968,0,1,[2,1,17,0,0]); sset(14179,1,1,[2,1,17,0,0])
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(OUT)
