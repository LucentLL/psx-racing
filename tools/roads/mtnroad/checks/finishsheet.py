# finishsheet.py <old.png> <new.png> <out.jpg> <text old> <text new> : the finish from above, before | after
import sys; from PIL import Image,ImageDraw,ImageFont
a,b=[Image.open(x).convert('RGB') for x in sys.argv[1:3]]; F=ImageFont.truetype('arialbd.ttf',24); f=ImageFont.truetype('arial.ttf',19); W,H=a.size; o=Image.new('RGB',(2*W+30,H+100),(16,16,16)); d=ImageDraw.Draw(o)
for i,(im,t,c) in enumerate(((a,sys.argv[4],(255,170,120)),(b,sys.argv[5],(140,230,140)))):
    x=10+i*(W+10); d.text((x,8),('BEFORE (as in PC146)','AFTER')[i],fill=c,font=F)
    for j,l in enumerate(t.split('|')): d.text((x,38+j*24),l,fill=(225,225,225),font=f)
    o.paste(im,(x,96))
o.save(sys.argv[3],quality=90); print(o.size)
