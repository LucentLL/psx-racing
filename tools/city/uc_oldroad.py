# uc/oldroad.py DATA : the old road beside Harris (piece 25416) begins as wide and in the same place as the piece before it (3184) ends; its first 35 m off the photo; no center line, the photo shows none (12-30: 8 ft sideways at (6488,12861))
import sys,struct; sys.path[:0]=['uc','.']; import streetfile as F,numpy as np
D=sys.argv[1]; k=F.Kit(D); L=k.L(25416); kn=[(310,216,28),(400,262,60),(410,385,15),(345,415,-10),(365,395,0)]   # left, right of the axis, center line (cm) at 0, 3.2, 13.2, 23.2, 33.2 m
for q in k.lane:
    a,_=k.lane[q]; h,K=k.lrec(a[25416],L)
    if K is None: print(q,'no record'); continue
    v=np.array(K[1]).copy(); print(q,v[:6].tolist(),'end of 3184',k.lrec(a[3184],k.L(3184))[1][1][-1].tolist() if a[3184][2]&1 else None); v[:5]=kn; r=a[25416]; a[25416]=r[:len(h)+6]+v.astype('<i2').tobytes(); assert len(a[25416])==len(r)
b=bytearray(k.LS[25416]); print('center line flag',b[3]); b[3]=0; k.LS[25416]=bytes(b); k.save(D+'_tmp',[])
import shutil,os
for f in('charlotte_city.bytes','charlotte_laneplan.bytes','charlotte_laneplan_read.bytes'): shutil.copy(D+'_tmp/'+F.R+f,D+'/'+F.R+f)
shutil.rmtree(D+'_tmp'); q=F.Kit(D); print('read back',q.LS[25416].hex(),q.lrec(q.lane['laneplan_read'][0][25416],L)[1][1][:3].tolist(),len(q.E))
