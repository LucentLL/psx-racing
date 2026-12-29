# ln40.py IN CITY OUT : lane sets and openings of the fourth ten places as photographed; the widths (left, right) stay MEDIANS'
import sys; IN,CT,OUT=sys.argv[1:4]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(IN); c=City(CT)
def sset(i,frm,to,n):
    r=l.r[i]; p=l.hdr(i); assert r[0]==frm,(i,r[0]); off=r[p-2:p] if r[2]&32 else b''
    l.r[i]=bytes([frm,to if to!=frm else 255,r[2]|8])+bytes(n)+off+r[p:]
# the five older pieces at 5 m stations whose mark was forgotten (MEDIANS, 12-29 03:20)
print('mark 16 for the five',rule_add(l,[1370,1371,5688,5689,5132]))
R,rest=rules(l)
def rset(i,kinds,new,end=None):
    global R; R=[r for r in R if not (r[0]==i and r[3] in kinds and (end is None or r[1]==end))]+[(i,e,s,k,a,b) for e,s,k,a,b in new]
FULL=[(0,2,2,0.,0.),(1,2,2,0.,0.)]; OPEN=(2,10,11,12,13)
# College south-west of 9th: three lanes, not two
sset(1326,7,7,[3,0,0,0,0]); rset(1326,OPEN,FULL)
# Davidson at 4th: the left turn lane north-west opens 84 m past 4th; north-east of 4th the one toward the next light opens at 76 m
rset(11121,OPEN,[(0,1,11,1.,84.),(0,1,10,0.,10.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
rset(6210,OPEN,[(1,0,11,1.,76.),(1,0,10,0.,10.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
# 4th before Davidson: four lanes, the left turn lane opens over the dotted line
sset(13292,8,8,[4,0,0,0,0]); rset(13292,OPEN,FULL); sset(10663,8,8,[4,0,0,0,0]); rset(10663,OPEN,FULL)
rset(13294,OPEN,[(0,0,11,1.,1.),(0,0,10,0.,8.),(1,2,2,0.,0.)])
# South Boulevard north-east of Bland: the left turn lane opens 20 m past the last crossing
rset(3574,OPEN,[(0,1,11,1.,20.),(0,1,10,0.,8.),(0,2,2,0.,0.),(1,2,2,0.,0.)])
# South Boulevard east of Carson: three lanes and a bicycle lane, the fourth lane begins where the bicycle lane ends
sset(20217,7,7,[3,0,0,0,0]); rset(20217,OPEN,FULL); rset(9585,OPEN+(1,),[(0,1,11,1.,18.),(0,1,10,0.,20.),(1,2,2,0.,0.)])
# Park Avenue east of South Tryon: hatched, a middle turn lane over the rails, then the second lane toward Tryon
sset(23195,0,1,[1,1,18,0,0]); rset(23195,OPEN+(4,20,21,22,23,24,25,26,27),[(0,2,23,0.,25.),(0,2,20,25.,45.),(1,0,4,0.,93.)]+FULL)
# McDowell at 4th: the turn lanes open on the left, within 8 m (MD, frames MDw MDe2)
rset(11427,OPEN,[(0,0,11,1.,1.),(0,0,10,0.,8.),(1,2,2,0.,0.)]); rset(7134,OPEN,[(0,0,11,1.,3.),(0,0,10,0.,8.),(1,2,2,0.,0.)]); rset(11706,OPEN,[(0,0,11,1.,1.),(0,0,10,0.,8.),(1,2,2,0.,0.)])
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(OUT)
