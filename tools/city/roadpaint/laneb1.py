# laneb1.py IN OUT : lane sets of two pieces of Tryon Street, read off the photo (the file had a width only)
import sys; from street import *
I,O=sys.argv[1:3]; l=Lanes(I)
for i,frm,to,n in((11472,1,0,(1,1,17,0,0)),(6258,2,1,(2,1,17,0,0)),(620,8,6,(2,0,0,0,0))):
    r=l.r[i]
    if r[2]&8: print(i,'has a set',list(r[:8])); continue
    assert r[0]==frm,(i,r[0]); l.r[i]=bytes([frm,to,r[2]|8])+bytes(n)+r[3:]; print(i,list(l.r[i][:8]))
l.write(O)
