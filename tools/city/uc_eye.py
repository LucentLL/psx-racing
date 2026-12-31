# uc/eye.py TILES OUT.png "ex,ez>tx,tz" .. : what a driver sees from (ex,ez) looking at (tx,tz), eye 1.2 m over the road
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from PIL import Image
S=[]
for q in sys.argv[3:]:
    (ex,ez),(tx,tz)=[tuple(map(float,p.split(','))) for p in q.split('>')]; T,C,K,U,X,n=seat.scene([sys.argv[1]],(ex+tx)/2,(ez+tz)/2,320); k=(K!=6)&(K!=20)&(K!=21)&(K!=8); y=seat.ground_y(T,K,ex,ez); y2=seat.ground_y(T,K,tx,tz)
    S.append(seat.view(T[k],C[k],K[k],U[k],X[k],n,np.array([ex,y+1.2,ez]),np.array([tx,y2+.2,tz])))
w=Image.new('RGB',(960*min(2,len(S))+0,(len(S)+1)//2*550))
for i,s in enumerate(S): w.paste(s,(960*(i%2),550*(i//2)))
w.save(sys.argv[2])
