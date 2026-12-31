# uc/alside.py GAME.png OUT.png x z up [north s ...] : a picture taken straight down in the game (pitch -89, 60 degrees) and the photo of the same frame at the same scale, one over the other
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground','D:/Claude Code/scratch_1224/ground/x144','C:/Users/mcgee/PSXWork/ground']; import ph; from photo_to_city import city_to_photo; from PIL import Image,ImageDraw,ImageFont
g=Image.open(sys.argv[1]).convert('RGB'); x0,z0,D=map(float,sys.argv[3:6]); W,H=g.size; f=H/2/np.tan(np.radians(30)); t=np.radians(1); v,u=np.mgrid[0:H,0:W]; a=(u+.5-W/2)/f; b=-(v+.5-H/2)/f   # ray = down*cos + north*sin of one degree
dy=-(np.cos(t)-b*np.sin(t)); dz=np.sin(t)+b*np.cos(t); X=x0+a/-dy*D; Z=z0+dz/-dy*D; O=np.zeros((H,W,3))
for j in range(0,H,128):
    for i in range(0,W,128):
        x=X[j:j+128,i:i+128]; z=Z[j:j+128,i:i+128]; c=(x.mean(),z.mean()); h=max(np.ptp(x),np.ptp(z))/2+1.5; n=int(2*h*f/D*1.3); im=np.array(ph.crop(*city_to_photo(*c),h,n)[0].convert('RGB')).astype(float); p=np.clip((x-c[0]+h)/(2*h)*n-.5,0,n-1.01); q=np.clip((h-(z-c[1]))/(2*h)*n-.5,0,n-1.01); I,J=p.astype(int),q.astype(int); r,s=(p-I)[...,None],(q-J)[...,None]
        O[j:j+128,i:i+128]=(im[J,I]*(1-r)+im[J,I+1]*r)*(1-s)+(im[J+1,I]*(1-r)+im[J+1,I+1]*r)*s
ok=(O.sum(2)>12).mean(1)>.97; r=np.flatnonzero(ok); lo,hi=(r.min(),r.max()+1) if len(r) else (0,H); print('rows with photo',lo,hi)
F=ImageFont.truetype('arialbd.ttf',30); B=[(Image.fromarray(O[lo:hi].clip(0,255).astype('uint8')),'PHOTO (2023)'),(g.crop((0,lo,W,hi)),'GAME, 12:30 PM')]; w=Image.new('RGB',(W,2*(hi-lo)+10),(255,255,255)); d=ImageDraw.Draw(w)
for k,(m,n) in enumerate(B): y=k*(hi-lo+10); w.paste(m,(0,y)); L=d.textlength(n,font=F); d.rectangle((0,y,L+24,y+44),fill=(0,0,0)); d.text((12,y+5),n,font=F,fill=(255,255,255))
w.save(sys.argv[2]); print(w.size)
