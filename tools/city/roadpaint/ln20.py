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
# marked parking lanes are closed to traffic (the coordinator, 12-28 22:51)
sset(967,0,0,[1,1,17,0,0]); rset(967,(11,2),[(0,2,2,0.,0.),(1,2,2,0.,0.)])
sset(968,0,1,[2,1,17,0,0]); sset(14179,1,1,[2,1,17,0,0])
# before Good Samaritan: one lane north and two south at the short piece 14178, the turn lane opens behind it
sset(14178,1,1,[2,1,17,0,0]); rset(14178,(0,2),[(0,2,2,0.,0.),(1,2,2,0.,0.)])
rset(2226,(2,10),[(0,2,2,0.,24.),(0,2,10,0.,12.),(1,2,2,0.,13.8)])
# West Brooklyn Village: two lanes to Church Street, the brick median, one lane to Tryon
sset(6416,2,2,[1,2,18,0,0]); rset(6416,range(20,28),[(0,2,23,0.,139.)])
# I-277 bridge: no record of the street's edges until now
knots(1115); knots(14177)
# West Morehead: the middle lane is a left turn lane to Winnifred, then one to South Tryon
sset(7147,2,3,[2,2,18,0,0]); knots(7147); rset(7147,(2,*range(20,28)),[(0,2,2,0.,0.),(1,2,2,0.,0.),(0,2,22,0.,4.5)])
sset(13635,2,3,[2,2,18,0,0]); rset(13635,(2,*range(20,28)),[(0,2,2,0.,0.),(1,2,2,0.,0.),(0,2,22,0.,24.),(0,2,21,24.,48.5)])
sset(13634,3,3,[3,2,17,0,0]); rset(13634,(2,),[(0,2,2,0.,0.),(1,2,2,0.,0.)])
# North Tryon at 13th: one lane each way before 13th, the second one north begins there; southbound the outer lane is the connector's
rset(14645,(10,11),[(1,2,10,0.,25.),(1,0,11,1.,90.),(1,1,11,1.,105.),(1,2,11,1.,90.)],end=1)
sset(4760,2,1,[2,1,17,0,0]); rset(4760,(10,11,2),[(0,2,2,0.,0.),(1,2,2,0.,0.)])
sset(11002,5,6,[2,0,0,0,0])
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(OUT)
