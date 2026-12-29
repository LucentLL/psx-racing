# railsee.py <stage> <out.jpg> <a-b,a-b,... game lap metres> <v0> <v1> <ppm> : rows of 60 m;  : the photo along the race road, shade lifted (local contrast), metres right of the lap on the side, lap metres along
import sys,numpy as np; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from stages import *; import strip as ST; from PIL import Image,ImageDraw; from scipy.ndimage import gaussian_filter
from sheets import SHIFT as SHD; sg,out,v0,v1,P=sys.argv[1],sys.argv[2],*map(float,sys.argv[4:7]); st=Stage(sg); W_=60.; RG=[]
for z in sys.argv[3].split(','):
    a,b=map(float,z.split('-')); g=lambda m: float(st.s[min(int(m/4),len(st.s)-1)]); a,b=max(g(a),0.),min(g(b),float(st.s[-1])-1)
    while a<b-3: RG.append((a,min(a+W_,b))); a+=W_
sh=SHD.get(sg,(-.5,1.5)); R=[]
for a,b in RG:
    q=np.arange(a,b,1/P); C,N=ST.frame(st,q); v=np.arange(v0,v1,1/P); X=C[None,:,0]+N[None,:,0]*v[:,None]+sh[0]; Z=C[None,:,1]+N[None,:,1]*v[:,None]+sh[1]; I=ST.sample(st,X,Z,12).astype(float)
    g=I.mean(2); m=gaussian_filter(g,P*2.5); s=np.sqrt(gaussian_filter((g-m)**2,P*2.5))+4; J=np.clip(I+(((g-m)/s*34+118)-g)[...,None],0,255).astype('uint8'); im=Image.fromarray(J); d=ImageDraw.Draw(im)
    for t in np.arange(np.ceil(q[0]/5)*5,q[-1],5): x=(t-q[0])*P; d.line([(x,0),(x,5 if t%20 else im.height)],fill=(255,255,0) if t%20 else (120,120,0)); t%20 or d.text((x+2,0),'%d'%t,fill=(255,255,0))
    for w in np.arange(np.ceil(v0/2)*2,v1,2): y=(w-v0)*P; d.line([(0,y),(8,y)],fill=(0,255,255)); d.text((10,y-5),'%d'%w,fill=(0,255,255)); 
    d.line([(0,-v0*P),(im.width,-v0*P)],fill=(255,0,0)); R.append(im)
o=Image.new('RGB',(int(W_*P),sum(i.height+6 for i in R))); y=0
for i in R: o.paste(i,(0,y)); y+=i.height+6
o.save(out,quality=90); print(o.size)
