# crops.py ZONE "U0 U1 V HALF" .. OUT [k=38] : plain color crops one under the other with u ticks, for telling yellow from white
import sys; A=[a for a in sys.argv[1:] if '=' not in a or ' ' in a]; kw=dict(a.split('=') for a in sys.argv[1:] if '=' in a and ' ' not in a); sys.argv=['x']
import strips as S; from PIL import Image,ImageDraw,ImageEnhance
K=float(kw.get('k',38)); R=[]
for a in A[1:-1]:
    u0,u1,v,h=map(float,a.split()); im=S.row(A[0],'u',u0,u1,v,h,K,plain=True,grid=False)[0].convert('RGB'); im=ImageEnhance.Color(im).enhance(float(kw.get('sat',2.2))); im=ImageEnhance.Contrast(im).enhance(1.3); d=ImageDraw.Draw(im)
    for u in range(int(u0)//5*5,int(u1)+1,5):
        x=(u-u0)*K; d.line((x,0,x,8),fill=(0,255,255)); d.text((x+2,0),str(u),fill=(255,255,0))
    import math
    for w in range(math.ceil(v-h),int(v+h)+1):
        y=(v+h-w)*K; d.line((0,y,6,y),fill=(0,255,255)); d.text((8,y-5),str(w),fill=(255,160,0))
    R.append(im)
W=max(i.width for i in R); H=sum(i.height+6 for i in R); O=Image.new('RGB',(W,H)); y=0
for i in R: O.paste(i,(0,y)); y+=i.height+6
O.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[-1],quality=92); print(O.size)
