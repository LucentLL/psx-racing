# eastpic.py NEWDIR TODAYDIR OUT.jpg : Eastway Drive at Central Avenue, photo | today | new, the road lying from left to right in the driving direction of each arm, and the driver's view today | new
import sys,os; A,B,OUT=sys.argv[1:4]; sys.argv=['x']; from street import *; import mos,numpy as np; from PIL import Image,ImageDraw,ImageFont
F=lambda s:ImageFont.truetype('arialbd.ttf',s); f=lambda s:ImageFont.truetype('arial.ttf',s); K=16.; ZS=[3318,3373,3428,3483,3538,3593]; X0=3357; HW=21.
def big(d):                      # north up, 16 px a meter, x X0-50..X0+50, z 3290.5..3620.5
    H=int((3593-3318+55)*K); I=Image.new('RGB',(1600,H),(255,0,255))
    for z in ZS: p=Image.open('%s/p%d_%d_on_top.ppm'%(d,X0,z)).convert('RGB'); I.paste(p.crop((0,10,1600,890)),(0,int((3620.5-z-27.5)*K)))
    return I
def ph(cx,cz,w,h): M=max(w,h); return Image.fromarray(np.array(mos.pmos(cx,cz,M,int(M*K))[0]).astype('u1')).crop((int((M-w)*K/2),int((M-h)*K/2),int((M+w)*K/2),int((M+h)*K/2)))
N,T=big(A),big(B)
def cut(I,z0,z1): return I.crop((int((50-HW)*K),int((3620.5-z1)*K),int((50+HW)*K),int((3620.5-z0)*K)))
R=[]
for t,z0,z1,rot in (('FROM THE NORTH (driving south, to the right)',3452,3602,Image.ROTATE_90),('FROM THE SOUTH (driving north, to the right)',3292,3442,Image.ROTATE_270)):
    row=[('PHOTO',ph(X0,(z0+z1)/2,2*HW,z1-z0)),('TODAY',cut(T,z0,z1)),('NEW',cut(N,z0,z1))]; row=[(n,i.transpose(rot).resize((1800,int(1800*2*HW/(z1-z0))),Image.LANCZOS)) for n,i in row]; R.append((t,row))
V=[(n,[Image.open('%s/view_%s_on.ppm'%(d,n)).convert('RGB').resize((895,481),Image.LANCZOS) for d in(B,A)]) for n in('south','north')]
h=R[0][1][0][1].height; W=1800; S=Image.new('RGB',(W,60+sum(34+3*(h+26) for _ in R)+2*(481+34)),(255,255,255)); d=ImageDraw.Draw(S); d.text((8,8),'EASTWAY DRIVE AT CENTRAL AVENUE. Test of lines and arrows only: width, curbs and islands are not fitted yet.',font=F(26),fill=(0,0,0)); y=56
for t,row in R:
    d.text((8,y),t,font=F(22),fill=(0,0,0)); y+=32
    for n,i in row: d.text((8,y),n,font=F(18),fill=(150,0,0)); S.paste(i,(0,y+22)); y+=h+26
    y+=2
for (n,(a,b)),t in zip(V,("DRIVER, FROM THE NORTH, right turn lane, 80 m before the crossing","DRIVER, FROM THE SOUTH, 105 m before the crossing")):
    d.text((8,y+6),t+': TODAY',font=F(18),fill=(150,0,0)); d.text((913,y+6),'NEW',font=F(18),fill=(150,0,0)); S.paste(a,(0,y+30)); S.paste(b,(905,y+30)); y+=515
S.save(OUT,quality=88); print(S.size)
