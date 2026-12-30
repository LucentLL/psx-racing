# vw.py PREFIX "ROAD,from,to,ylo,yhi" ... : stretches, photo | new lines on the photo | new, from one load
import sys; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,lap7,numpy as np; from PIL import Image,ImageDraw
O,c,_=lap7.final(); D='C:/Users/mcgee/PSXWork/lanes145/paint/v/'
for k,q in enumerate(A[1:]):
    nm,a,b,y0,y1=q.split(','); a,b,y0,y1=map(float,(a,b,y0,y1)); r=O[nm]; s,y,X=V.frame(r,a,b,y0,y1); ph=Image.fromarray(V.photo(X)); ov=ph.copy(); d=ImageDraw.Draw(ov)
    for R in O.values():
        for p,col,ds,wd,_ in V.lines(R):
            z=V.proj(r,p); m=(z[:,0]>s[0])&(z[:,0]<s[-1])&(z[:,1]>y0)&(z[:,1]<y1)
            if m.sum()>1: d.line([((u-s[0])*V.PX,(y[0]-v)*V.PX) for u,v in z[m]],fill=(0,255,255) if col=='w' else (255,0,255),width=1)
    V.stack([ph,ov,V.new(O,r,s,y,X,c)],['PHOTO  '+nm,'NEW LINES ON THE PHOTO','NEW PROFILE'],s,D+'%s%d.jpg'%(A[0],k+1))
