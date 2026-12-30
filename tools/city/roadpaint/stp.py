# stp.py OUT PIECE from to ylo yhi [..] : straightened photo along one piece of the map
import sys; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']; import os
import lapview as V,numpy as np,roadline as RL; from PIL import Image,ImageDraw; import streetnum as S
c=S.city(); I=[]
class R: pass
for k in range(1,len(A),5):
    i,a,b,y0,y1=int(A[k]),*map(float,A[k+1:k+5]); r=R(); r.B=RL.Smooth(np.array(c.P[i],float)[:,:2],40.,1.); r.g=r.B.g; r.L=float(len(r.g)-1); s,y,X=V.frame(r,a,b,y0,y1); im=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(im); P=V.PX
    for v in range(int(np.ceil(y0)),int(y1)+1): u=(y[0]-v)*P; [d.line([(x,u),(x+14,u)],fill=(255,0,0) if v%5 else (0,255,0)) for x in(0,im.width-14)]; d.text((16,u-6),str(v),fill=(255,255,0),font=V.F)
    for v in range(int(np.ceil(a/10))*10,int(b),10): d.line([((v-s[0])*P,0),((v-s[0])*P,8)],fill=(255,0,0)); d.text(((v-s[0])*P+2,8),str(v),fill=(255,255,0),font=V.F)
    I.append(im)
W=max(i.width for i in I); o=Image.new('RGB',(W,sum(i.height+4 for i in I))); h=0
for i in I: o.paste(i,(0,h)); h+=i.height+4
o.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[0],quality=90); print(o.size)
