# phxz.py OUT.jpg "x,z,size m;.." [px per m] : photo squares, north up, with a grid of city meters at the border
import sys; O,Q=sys.argv[1:3]; K=float(sys.argv[3]) if len(sys.argv)>3 else 20.; sys.argv=['x']; import mos,numpy as np; from PIL import Image,ImageDraw
T=[]
for q in Q.split(';'):
    x,z,M=map(float,q.split(',')); Z=int(M*K); im=mos.pmos(x,z,M,Z)[0]; im=im if isinstance(im,Image.Image) else Image.fromarray(np.uint8(np.array(im))); im=im.convert('RGB'); d=ImageDraw.Draw(im)
    for g in range(int(np.ceil((x-M/2)/5))*5,int(x+M/2)+1,5): u=(g-(x-M/2))*K; d.line([(u,0),(u,8)],fill=(255,0,255),width=2); d.text((u+3,2),str(g),fill=(255,0,255))
    for g in range(int(np.ceil((z-M/2)/5))*5,int(z+M/2)+1,5): v=((z+M/2)-g)*K; d.line([(0,v),(8,v)],fill=(255,0,255),width=2); d.text((10,v-6),str(g),fill=(255,0,255))
    T.append(im)
W=Image.new('RGB',(sum(t.width+8 for t in T),max(t.height for t in T)),'white'); u=0
for t in T: W.paste(t,(u,0)); u+=t.width+8
W.save(O,quality=90); print(O,W.size)
