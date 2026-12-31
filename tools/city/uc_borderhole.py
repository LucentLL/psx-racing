# uc/borderhole.py TILES TODAY LAPCHECK.tsv : the spots at the edge of the baked tiles that nothing covers: does the neighbor tile of today's game cover them? (that is what ships beside them)
import sys,csv,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from ccy import lay
T,O=sys.argv[1:3]
for l in open(sys.argv[3]):
    q=l.rstrip('\n').split('\t')
    if q[0]!='EDGE' or q[-2]!='NEW': continue
    x,z=float(q[1]),float(q[2]); Q,C,K,_,_,_=seat.scene([T,O],x,z,24); K=np.array(K); n=c=0
    for a in np.arange(-6,6.1,.5):
        for b in np.arange(-6,6.1,.5): c+=1; n+=not lay(Q,K,x+a,z+b)
    print('%.0f,%.0f'%(x,z),q[3],'sq ft open alone; with today\'s neighbor beside it: %.1f sq ft open of a 39 ft square'%(n*.25/.0929))
