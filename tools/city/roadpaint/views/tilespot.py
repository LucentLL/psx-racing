# tilespot.py TILES OUT PX x z HALF [x z HALF ..] : photo | finished tile, north up, a tick every 20 m
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw; g=V.tiles(); P=float(A[2]); I=[]
for k in range(3,len(A)-2,3):
    x,z,h=map(float,A[k:k+3]); n=int(2*h*P); X=np.stack(np.meshgrid(x-h+(np.arange(n)+.5)/P,z+h-(np.arange(n)+.5)/P),-1); a=Image.fromarray(V.photo(X)); b=Image.fromarray(V.game(X,np.zeros(n)+1.,g)); o=Image.new('RGB',(2*n+8,n+18)); o.paste(a,(0,18)); o.paste(b,(n+8,18)); d=ImageDraw.Draw(o); d.text((2,2),'(%.0f,%.0f) half %.0f m'%(x,z,h),fill=(255,255,0))
    for q in range(int(np.ceil((x-h)/20))*20,int(x+h),20): [d.line((off+(q-x+h)*P,18,off+(q-x+h)*P,24),fill=(255,255,0)) or d.text((off+(q-x+h)*P+2,18),str(q),fill=(255,255,0)) for off in(0,n+8)]
    for q in range(int(np.ceil((z-h)/20))*20,int(z+h),20): [d.line((off,18+(z+h-q)*P,off+6,18+(z+h-q)*P),fill=(255,255,0)) or d.text((off+8,12+(z+h-q)*P),str(q),fill=(255,255,0)) for off in(0,n+8)]
    I.append(o)
o=Image.new('RGB',(max(i.width for i in I),sum(i.height+4 for i in I))); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[1],quality=90); print(o.size)
