# pairs.py <out.jpg> <old folder> <new folder> <name[=photo.jpg]> ... : old | new (| the photo from above) per camera, one row each
import sys,os; from PIL import Image,ImageDraw,ImageFont
out,a,b=sys.argv[1:4]; W=900; F=ImageFont.truetype('arial.ttf',26); R=[]
for q in sys.argv[4:]:
    n,_,ph=q.partition('='); C=[]
    for d,t in((a,'PC148'),(b,'new')):
        f=os.path.join(d,n+'.png'); im=Image.open(f).convert('RGB') if os.path.exists(f) else Image.new('RGB',(1600,900),(40,40,40)); im=im.resize((W,int(im.height*W/im.width))); g=ImageDraw.Draw(im); g.rectangle((0,0,420,36),fill=(0,0,0)); g.text((8,3),n.replace('cam_','')+' | '+(t if os.path.exists(f) else t+': no picture'),fill='white',font=F); C.append(im)
    h=C[0].height
    if ph: im=Image.open(ph).convert('RGB'); im=im.resize((int(im.width*h/im.height),h)); g=ImageDraw.Draw(im); g.rectangle((0,0,130,36),fill=(0,0,0)); g.text((8,3),'photo',fill='white',font=F); C.append(im)
    r=Image.new('RGB',(sum(i.width for i in C)+6*len(C),h+6)); x=0
    for i in C: r.paste(i,(x,0)); x+=i.width+6
    R.append(r)
s=Image.new('RGB',(max(r.width for r in R),sum(r.height for r in R))); y=0
for r in R: s.paste(r,(0,y)); y+=r.height
s.save(out,quality=88); print(out,s.size)
