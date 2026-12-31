# uc/owstrip.py OUTPREFIX TILES s0 s1 [len=250] [y0=-45] [y1=70] [k=6] : photo laid straight along the street over my tiles in the same frame, one picture per len meters; stations and feet marked
import os,sys,math,numpy as np; os.environ['SIG']='1'; os.environ.setdefault('OWEND','4300'); A=sys.argv; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']; sys.argv=[A[0]]; import seat,ph,ow; from photo_to_city import city_to_photo; from PIL import Image,ImageDraw,ImageFont
f,TL=A[1:3]; s0,s1=map(float,A[3:5]); g=lambda i,d:float(A[i]) if len(A)>i else d; L,y0,y1,k=g(5,250.),g(6,-45.),g(7,70.),g(8,6.); F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',18)
def pick(im,h,P,c):
    Z=im.shape[0]; x=(P[:,0]-c[0]+h)/(2*h)*Z-.5; y=(h-(P[:,1]-c[1]))/(2*h)*Z-.5; i=np.clip(np.floor(x).astype(int),0,Z-2); j=np.clip(np.floor(y).astype(int),0,Z-2); u,v=np.clip(x-i,0,1)[:,None],np.clip(y-j,0,1)[:,None]
    return (im[j,i]*(1-u)+im[j,i+1]*u)*(1-v)+(im[j+1,i]*(1-u)+im[j+1,i+1]*u)*v
a=s0; n=0
while a<s1-5:
    b=min(a+L,s1); W,H=int((b-a)*k),int((y1-y0)*k); S,Y=np.meshgrid(a+(np.arange(W)+.5)/k,y1-(np.arange(H)+.5)/k); P=np.asarray(ow.xy(np.c_[S.ravel(),Y.ravel()])); lo_,hi_=P.min(0),P.max(0); c0=(lo_+hi_)/2
    T,C,K,U,X,N=seat.scene([TL],c0[0],c0[1],max(hi_-lo_)/2+300); q0=(K!=6)&(K!=20)&(K!=21)&(K!=8); lo=T.reshape(len(T),-1,3).min(1); hi=T.reshape(len(T),-1,3).max(1); O=np.zeros((2,H*W,3)); bl=(((S-a)//30)*100+((y1-Y)//30)).ravel().astype(int)
    for v in np.unique(bl):
        m=bl==v; Q=P[m]; c=Q.mean(0); h=np.abs(Q-c).max()+1.; Z=int(2*h*k*1.25)
        try: O[0][m]=pick(np.array(ph.crop(*city_to_photo(*c),h,Z)[0].convert('RGB')).astype(float),h,Q,c)
        except Exception: pass
        x,z=c; r=h*1.15; q=q0&(hi[:,0]>x-r)&(lo[:,0]<x+r)&(hi[:,2]>z-r)&(lo[:,2]<z+r)
        if q.any(): y=seat.ground_y(T[q],K[q],x,z); O[1][m]=pick(np.array(seat.view(T[q],C[q],K[q],U[q],X[q],N,np.array([x,y+200.,z-.004]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(h/200.))).convert('RGB')).astype(float),h,Q,c)
    im=Image.new('RGB',(W,2*H+50)); d=ImageDraw.Draw(im)
    for i,t in enumerate(('PHOTO','OUR TILES')): im.paste(Image.fromarray(O[i].reshape(H,W,3).clip(0,255).astype('uint8')),(0,i*(H+25)+25)); d.text((4,i*(H+25)+2),t,font=F,fill='white')
    for t in range(int(a//50*50)+50,int(b)+1,50): d.line(((t-a)*k,18,(t-a)*k,25),fill='yellow'); d.text(((t-a)*k+3,2),str(t),font=F,fill='yellow')
    im.save('%s_%04d.png'%(f,a)); print(im.size,int(a),flush=True); a=b; n+=1
