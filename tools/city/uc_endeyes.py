# uc/endeyes.py TILES OUT.png "name:x,z" .. : the driver's view from the race road toward an open end, both directions of travel (165 ft before the nearest place), a red board 3 ft high and 10 ft wide standing at the end
import os,sys,numpy as np; EYE=float(os.environ.get('EYE','1.2')); OFF=[int(v) for v in os.environ.get('OFF','-25,25').split(',')]; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from PIL import Image,ImageDraw
L=np.load('uc/lap_c7.npy'); L=np.vstack([L,L[:1]]); c=np.r_[0,np.cumsum(np.hypot(*np.diff(L,axis=0).T))]; s=np.arange(0,c[-1],2.); R=np.c_[np.interp(s,c,L[:,0]),np.interp(s,c,L[:,1])]; S=[]
for a in sys.argv[3:]:
    n,p=a.split(':'); e=np.array(list(map(float,p.split(',')))); d=np.hypot(*(R-e).T); i=int(d.argmin())
    for g,w in((OFF[0],'one direction'),(OFF[1],'other direction')):
        o=R[(i+g)%len(R)]; m=(o+e)/2; T,C,K,U,X,nm=seat.scene([sys.argv[1]],*m,d[i]/2+90); k=(K!=6)&(K!=20)&(K!=21)&(K!=8); y=seat.ground_y(T[k],K[k],*o); y2=seat.ground_y(T[k],K[k],*e); print(n,w,'eye',o.round(0),y,'end',y2)
        u=(e-o)/np.hypot(*(e-o)); v=np.array((-u[1],u[0]))*1.5; q=[np.array((e[0]-v[0],y2,e[1]-v[1])),np.array((e[0]+v[0],y2,e[1]+v[1])),np.array((e[0]+v[0],y2+.9,e[1]+v[1])),np.array((e[0]-v[0],y2+.9,e[1]-v[1]))]
        t=np.array([[q[0],q[1],q[2]],[q[0],q[2],q[3]],[q[0],q[2],q[1]],[q[0],q[3],q[2]]]); j=np.flatnonzero(k); c0=np.repeat(np.array([[255,0,0]],dtype=C.dtype) if C.ndim==2 and C.shape[1]==3 else C[j[:1]],4,0); T2=np.concatenate([T[j],t]); C2=np.concatenate([C[j],c0]); K2=np.concatenate([K[j],np.repeat(K[j[:1]],4)]); U2=np.concatenate([U[j],np.repeat(U[j[:1]]*0,4,0)]); X2=np.concatenate([X[j],np.repeat(X[j[:1]]*0-(1 if X.dtype.kind=='i' else 0),4,0)])
        im=seat.view(T2,C2,K2,U2,X2,nm,np.array([o[0],y+EYE,o[1]]),np.array([e[0],y2+.5,e[1]])).convert('RGB'); ImageDraw.Draw(im).text((12,10),'%s, %s, end %.0f ft from here'%(n,w,np.hypot(*(e-o))/.3048),fill=(255,255,0)); S.append(im)
w=Image.new('RGB',(1928,(len(S)+1)//2*550))
for i,q in enumerate(S): w.paste(q,(968*(i%2),550*(i//2)))
w.save(sys.argv[2])
