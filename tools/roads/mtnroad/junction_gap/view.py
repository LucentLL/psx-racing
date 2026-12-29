# view.py <out.jpg> <x0> <z1> <w> <h> <ppm> : the photo north up, moved onto the map (no shift left: a point on it IS the map place), with a grid every 10 m and the lap's line
import sys; sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/gapj'); from yframe import *
o=sys.argv[1]; x0,z1,w,h,P=map(float,sys.argv[2:7]); xs=np.arange(x0,x0+w,1/P); zs=np.arange(z1,z1-h,-1/P); X,Z=np.meshgrid(xs,zs); im=Image.fromarray(ST.sample(st,X+SHF[0],Z+SHF[1],12)); d=ImageDraw.Draw(im,'RGBA'); f=ImageFont.truetype('arial.ttf',14)
for a in range(math.ceil(x0/10)*10,int(x0+w)+1,10): d.line([((a-x0)*P,0),((a-x0)*P,h*P)],fill=(255,255,0,60)); d.text(((a-x0)*P+2,1),str(a),fill=(255,255,0),font=f)
for a in range(math.ceil((z1-h)/10)*10,int(z1)+1,10): d.line([(0,(z1-a)*P),(w*P,(z1-a)*P)],fill=(255,255,0,60)); d.text((1,(z1-a)*P+1),str(a),fill=(255,255,0),font=f)
L=st.at(np.arange(0.,300.,1.)); d.line([((x-x0)*P,(z1-z)*P) for x,z in L],fill=(255,0,0,120),width=1)
im.save(o,quality=90); print(im.size)
