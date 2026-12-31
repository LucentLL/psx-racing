# uc/owtop.py OUT.png TILES [k=6] : straight down on the owner's stretch, pasted from squares of 40 m, same frame as the photo in owsheet.py ; 'ph' as TILES = the photo
import os,sys,math,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']; import seat,ph; from photo_to_city import city_to_photo; from PIL import Image
f,TL=sys.argv[1:3]; k=int(sys.argv[3]) if len(sys.argv)>3 else 6; X0,Z0,X1,Z1=[int(v) for v in(sys.argv[4].split(',') if len(sys.argv)>4 else '6380,1980,6920,2180'.split(','))]; n=20; W,H=(X1-X0)*k,(Z1-Z0)*k; o=Image.new('RGB',(W,H)); Z=2*n*k
if TL!='ph': T,C,K,U,X,N=seat.scene([TL],(X0+X1)/2,(Z0+Z1)/2,max(X1-X0,Z1-Z0)/2+60); q0=(K!=6)&(K!=20)&(K!=21)&(K!=8); lo=T.reshape(len(T),-1,3).min(1); hi=T.reshape(len(T),-1,3).max(1)
for x in range(X0+n,X1,2*n):
    for z in range(Z0+n,Z1,2*n):
        if TL=='ph':
            try: im=ph.crop(*city_to_photo(x,z),n,Z)[0].convert('RGB')
            except Exception: continue
        else:
            m=n*1.3; q=q0&(hi[:,0]>x-m)&(lo[:,0]<x+m)&(hi[:,2]>z-m)&(lo[:,2]<z+m)
            if not q.any(): continue
            y=seat.ground_y(T[q],K[q],x,z); im=seat.view(T[q],C[q],K[q],U[q],X[q],N,np.array([x,y+200.,z-.004]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(n/200.)))
        o.paste(im,((x-n-X0)*k,H-(z+n-Z0)*k))
o.save(f); print(o.size)
