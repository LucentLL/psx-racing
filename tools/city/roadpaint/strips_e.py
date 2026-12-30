import sys,subprocess,os; from PIL import Image,ImageDraw,ImageFont; OUT,L,h,k,n=sys.argv[1:6]; n=int(n); F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',16); I=[]
for z in L.split(';'):
    i,a,b=z.split(':'); T='tmp/_st.jpg'
    if os.path.exists(T): os.remove(T)
    r=subprocess.run(['py','-3','eye.py',T,i,a,b,h,k,k],capture_output=True,text=True,stdin=subprocess.DEVNULL)
    if not os.path.exists(T): print(i,r.stderr[-200:]); continue
    im=Image.open(T).convert('RGB'); ImageDraw.Draw(im).text((60,3),'%s %s-%s'%(i,a,b),fill=(255,255,0),font=F); I.append(im)
W=max(x.width for x in I); H=max(x.height for x in I); o=Image.new('RGB',(W*n,H*-(-len(I)//n)),(255,255,255))
for k,x in enumerate(I): o.paste(x,(W*(k%n),H*(k//n)))
o.save(OUT,quality=90); print(OUT,o.size)
