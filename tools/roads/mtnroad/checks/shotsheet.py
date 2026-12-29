# shotsheet.py <dir> <out.jpg> <cols> <width> <name>... : several views of one run on one sheet, named
import sys,os; from PIL import Image,ImageDraw,ImageFont
D,O,C,W=sys.argv[1],sys.argv[2],int(sys.argv[3]),int(sys.argv[4]); N=sys.argv[5:]; F=ImageFont.truetype('arialbd.ttf',18); I=[]
for n in N:
    p=os.path.join(D,n if n.endswith('.png') else n+'.png')
    if not os.path.exists(p): p=os.path.join(D,'cam_'+n+'.png')
    im=Image.open(p).convert('RGB'); im=im.resize((W,int(im.height*W/im.width)),Image.LANCZOS); d=ImageDraw.Draw(im); d.rectangle((0,0,10+10*len(n),24),fill=(0,0,0)); d.text((5,2),n,fill=(255,230,120),font=F); I.append(im)
R=[I[i:i+C] for i in range(0,len(I),C)]; H=[max(i.height for i in r) for r in R]; o=Image.new('RGB',(C*W+(C-1)*6,sum(H)+6*(len(H)-1))); y=0
for r,h in zip(R,H):
    for k,i in enumerate(r): o.paste(i,(k*(W+6),y))
    y+=h+6
o.save(O,quality=88); print(o.size)
