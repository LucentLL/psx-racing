# eyes.py PREFIX "piece:a:b:half;..." [per picture=2] : several places of eye.py side by side
import sys,subprocess,os; from PIL import Image,ImageDraw,ImageFont
pre,L=sys.argv[1:3]; n=int(sys.argv[3]) if len(sys.argv)>3 else 2; J=[z.split(':') for z in L.split(';')]; F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',18); T='tmp/_eye.jpg'
for k in range(0,len(J),n):
    I=[]
    for i,a,b,h in J[k:k+n]:
        if os.path.exists(T): os.remove(T)
        r=subprocess.run(['py','-3','eye.py',T,i,a,b,h,'22',str(int(1000/(2*float(h))))],capture_output=True,text=True,stdin=subprocess.DEVNULL); print(r.stdout.strip()[-120:],r.stderr[-200:]); im=Image.open(T).convert('RGB'); o=Image.new('RGB',(im.width,im.height+22),(255,255,255)); o.paste(im,(0,22)); ImageDraw.Draw(o).text((60,1),'%s  %s-%s'%(i,a,b),fill=(0,0,0),font=F); I.append(o)
    o=Image.new('RGB',(sum(x.width for x in I),max(x.height for x in I)),(255,255,255)); x=0
    for q in I: o.paste(q,(x,0)); x+=q.width
    f='%s_%d.jpg'%(pre,k//n); o.save(f,quality=90); print(f,o.size)
