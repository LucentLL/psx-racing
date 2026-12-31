# uc/fixlots.py LOTPLAN.. : the lots' plan without its last section ("FILL", 112,304 pieces of the whole city, lost by uc/lotlink.py on 12-30 14:56) gets it back from the game's own file
import sys,lots9
a=open('C:/Users/mcgee/PSXLab/CityPlan/charlotte_lotplan.bytes','rb').read(); h0,P0,r0=lots9.read(a); i=r0.index(b'FILL')
for f in sys.argv[1:]:
    b=open(f,'rb').read(); h,P,r=lots9.read(b)
    if b'FILL' in r: print(f[-60:],'has it'); continue
    if len(r)!=i: sys.exit('STOP: %s: %d bytes behind the lots, the game has %d'%(f,len(r),i))
    open(f,'wb').write(b+r0[i:]); print(f[-60:],len(b),'->',len(b)+len(r0)-i)
