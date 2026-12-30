# uc/walkhand.py DATA_IN DATA_OUT : sidewalks set by hand from the photo (12-30), walk plan and planting strip plan together; every other byte stays
import sys; sys.argv=[sys.argv[0],sys.argv[1],sys.argv[2]]; O=sys.argv[2]; sys.argv=[sys.argv[0],sys.argv[1]]; src=open('uc/walksay.py').read().split("if __name__")[0]; exec(src); import os
w,s=bytearray(w),bytearray(s)
SET=[(9721,1,range(1,3),0,0,'University City Blvd westbound past Harris: the photo has no sidewalk along the street, only the landing at the crosswalk and a path into the park'),
     (9721,1,range(0,1),30,0,'the landing itself, at the curb'),
     (9445,1,range(0,1),22,29,'Tryon north at (5475,11672): in one line with the walk of the next piece (it jumped by its own width)'),
     (9723,1,range(7,8),20,19,'University City Blvd westbound at (5961,11970): the walk runs on to the driveway')]
for e,sd,R,wd,st,why in SET:
    o,n,s0,A,B,wa,wb=W[e]; q0=S[e][0]
    for i in R:
        if i<n: w[o+10+2*i+sd]=wd; s[q0+6+4*i+sd]=st; s[q0+6+4*i+2+sd]=wd
    x=[w[o+10+2*i+sd] for i in range(n)]; w[o+6+sd]=1 if any(x) else 0
    if not any(x): w[o+8+sd]=0
    print(e,'side',sd,x,why)
for nm,b in(('charlotte_walkplan.bytes',w),('charlotte_walkstrip.bytes',s)): t=O+'/Assets/PSXRacing/Resources/'+nm; a=open(f(nm),'rb').read(); assert len(a)==len(b); open(t,'wb').write(b); print(nm,sum(p!=q for p,q in zip(a,b)),'bytes changed')
# (12-30 15:45) A CURB'S HOLE: the program takes a street for a country road, without a curb, where no sidewalk lies within 60 m on either side; between two sidewalks 130 to 180 m apart that leaves a hole of 10 to 26 m in a curb that
# is there before and after (University East, two places on the lap). The verdict of the median's side, where nobody walks, goes from "none" to "not known": then the program asks no such question, and nothing else changes.
w=bytearray(open(O+'/Assets/PSXRacing/Resources/charlotte_walkplan.bytes','rb').read())
for e,x,z in((4059,5752,11837),(6286,6693,12310),(11619,7189,12584),(11620,7196,12588)):
    o,n,s0,A,B,wa,wb=W[e]; assert not any(w[o+10+2*i] for i in range(n)) and struct.unpack_from('b',w,o+7)[0]==1; struct.pack_into('b',w,o+6,-1); print('no hole in the curb of',e,'at',(x,z))
open(O+'/Assets/PSXRacing/Resources/charlotte_walkplan.bytes','wb').write(w)
