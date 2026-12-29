# strip3.py ZONE "U0 U1 V HALF" .. OUT : several narrow strips under each other, 50 px a m, up to 30 m wide each
import sys; A=sys.argv[1:]; sys.argv=['x']
import strips as S; from PIL import Image
R=[]
for a in A[1:-1]:
    u0,u1,v,h=map(float,a.split()); R.append(S.row(A[0],'u',u0,u1,v,h,50)[0])
W=max(i.width for i in R); I=Image.new('RGB',(W,sum(i.height+8 for i in R))); y=0
for i in R: I.paste(i,(0,y)); y+=i.height+8
o=A[-1]; I.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+o,quality=92); print(I.size)
