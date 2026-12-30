# arrows.py OUT "piece:s:top:bottom;.." : single arrows of the photo true to scale (80 px a meter), 8 m along the road each, ruler in meters outside
import sys,subprocess,os; from PIL import Image,ImageDraw,ImageFont; OUT,L=sys.argv[1:3]; F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',18); I=[]
for z in L.split(';'):
    i,s,t,b=z.split(':'); s=float(s); T='tmp/_arr.jpg'
    if os.path.exists(T): os.remove(T)
    r=subprocess.run(['py','-3','eye.py',T,i,str(s-4),str(s+4),'13','80','80'],env={**os.environ,'CUT':t+','+b},capture_output=True,text=True,stdin=subprocess.DEVNULL); print(r.stdout.strip()[-80:],r.stderr[-150:]); im=Image.open(T).convert('RGB'); ImageDraw.Draw(im).text((60,3),'%s s %g'%(i,s),fill=(255,255,0),font=F); I.append(im)
n=2; W=max(x.width for x in I); H=max(x.height for x in I); o=Image.new('RGB',(W*n,H*-(-len(I)//n)),(255,255,255))
for k,x in enumerate(I): o.paste(x,(W*(k%n),H*(k//n)))
o.save(OUT,quality=92); print(OUT,o.size)
