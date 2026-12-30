# ln30.py IN CITY OUT : lane sets and openings of the third ten places as photographed; the widths (left, right) stay MEDIANS'
import sys; IN,CT,OUT=sys.argv[1:4]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(IN); c=City(CT)
def sset(i,frm,to,n):
    r=l.r[i]; p=l.hdr(i); assert r[0]==frm,(i,r[0]); off=r[p-2:p] if r[2]&32 else b''
    l.r[i]=bytes([frm,to if to!=frm else 255,r[2]|8])+bytes(n)+off+r[p:]
R,rest=rules(l)
def rset(i,kinds,new,end=None):
    global R; R=[r for r in R if not (r[0]==i and r[3] in kinds and (end is None or r[1]==end))]+[(i,e,s,k,a,b) for e,s,k,a,b in new]
FULL=[(0,2,2,0.,0.),(1,2,2,0.,0.)]; OPEN=(2,10,11,12,13)
# 5th Street: three lanes from College to the arena, a left turn lane to Brevard opens over the dotted line (s 215 to 243); three lanes past Caldwell, the fourth is a parking lane
sset(621,8,8,[4,0,0,1,0]); rset(621,OPEN,[(0,0,11,1.,243.),(0,0,10,0.,27.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
sset(6042,8,7,[3,0,0,0,0]); rset(6042,OPEN,FULL); sset(6351,8,7,[3,0,0,0,0]); rset(6351,OPEN,FULL)
# 6th Street west of Brevard: two lanes (the bicycle lanes behind the dividers are the rest)
sset(1423,7,6,[2,0,0,0,0]); rset(1423,OPEN,FULL)
# 4th Street west of Caldwell: three lanes and a parking lane
sset(5922,8,7,[3,0,0,0,0]); rset(5922,OPEN,FULL); sset(6017,8,7,[3,0,0,0,0]); rset(6017,OPEN,FULL)
# 3rd Street: three lanes at Brevard, the fourth opens 12 m past the parking lane's end
sset(6014,7,7,[3,0,0,0,0]); rset(6014,OPEN,FULL); rset(2875,OPEN,[(0,0,11,1.,12.),(0,0,10,0.,6.),(1,2,2,0.,0.)])
# College past the parking lane: four lanes to 3rd Street
sset(10790,7,8,[4,0,0,0,0]); rset(10790,OPEN,[(0,0,11,1.,10.),(0,0,10,0.,6.),(1,2,2,0.,0.)])
# Caldwell northbound: the left turn lane to Trade opens; southbound past 5th: the right lane opens behind the hatched corner
sset(5923,6,7,[3,0,0,1,0]); rset(5923,OPEN,[(0,0,11,1.,82.),(0,0,10,0.,20.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
rset(3614,OPEN,[(0,1,11,1.,40.),(0,1,10,0.,12.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
# Martin Luther King Jr. Boulevard west of Brevard: two lanes each way, then two and one, then three to College and two back
sset(3500,1,1,[2,1,17,0,0])   # (the right-turn lane behind the hatching at Brevard is on the photo, no car of the game uses it)
rset(3500,OPEN,FULL)
sset(17593,0,2,[3,1,17,0,0]); rset(17593,OPEN,[(0,1,11,1.,77.),(0,1,10,0.,15.),(1,2,2,0.,0.)])
sset(17592,2,3,[3,2,17,0,0]); rset(17592,OPEN,[(0,0,11,1.,10.),(0,0,10,0.,6.),(1,2,2,0.,0.)])
# east of Brevard: one lane each way and a middle lane, first the left turn of the traffic toward Caldwell's end, then the second lane toward Brevard
sset(3499,1,1,[1,1,18,0,0]); rset(3499,OPEN+(0,4,20,21,22,23,24,25,26,27),[(0,2,22,0.,50.),(0,2,21,63.,128.),(0,0,4,0.,50.),(1,0,4,0.,65.)]+FULL)
# Brevard south of it: one lane south, two north
sset(3507,0,1,[1,2,17,0,0]); rset(3507,OPEN,FULL)
# Trade between the two Caldwells: the left turn lane's width goes on in the middle
sset(15290,2,3,[2,2,18,0,0]); rset(15290,OPEN,FULL)
# a lane that is there from the block's start, not opened over half the block
rset(6041,OPEN,FULL)
for i in (16608,16587,11417): rset(i,OPEN,[(0,0,11,1.,10.),(0,0,10,0.,6.),(1,2,2,0.,0.)])
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(OUT)
