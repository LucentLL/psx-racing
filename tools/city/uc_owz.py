# uc/owz.py OUT.png TILES|ph x,z,half .. : close-ups straight down, whole stretch loaded once
import os,sys,math,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']; import seat,ph; from photo_to_city import city_to_photo; from PIL import Image
f,TL=sys.argv[1:3]; Z=640; _p=np.array([[float(v) for v in q.split(',')[:2]] for q in sys.argv[3:]]); _c=(_p.min(0)+_p.max(0))/2; T,C,K,U,X,N=seat.scene([TL],_c[0],_c[1],300+np.abs(_p-_c).max()+60); q0=(K!=6)&(K!=20)&(K!=21)&(K!=8); lo=T.reshape(len(T),-1,3).min(1); hi=T.reshape(len(T),-1,3).max(1); A=sys.argv[3:]; w=Image.new('RGB',((Z+4)*len(A),2*Z+4))
for i,a in enumerate(A):
    x,z,h=map(float,a.split(',')); m=h*1.3; q=q0&(hi[:,0]>x-m)&(lo[:,0]<x+m)&(hi[:,2]>z-m)&(lo[:,2]<z+m); y=seat.ground_y(T[q],K[q],x,z); w.paste(seat.view(T[q],C[q],K[q],U[q],X[q],N,np.array([x,y+200.,z-.004]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(h/200.))),((Z+4)*i,Z+4))
    try: w.paste(ph.crop(*city_to_photo(x,z),h,Z)[0].convert('RGB'),((Z+4)*i,0))
    except Exception as e: print(a,'no photo')
w.save(f)
