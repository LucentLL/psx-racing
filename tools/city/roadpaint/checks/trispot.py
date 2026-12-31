# trispot.py TILES_NEW OUT PX x z HALFX HALFZ .. : photo | today's tile | new tile, north up
import sys,os; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']; os.environ['TILES']='C:/Users/mcgee/PSXWork/tiles144f'
import lapview as V,numpy as np; from PIL import Image,ImageDraw; g0=V.tiles(); V.TL=A[0]; g1=V.tiles(); P=float(A[2]); I=[]
for k in range(3,len(A)-3,4):
    x,z,h,v=map(float,A[k:k+4]); n,m=int(2*h*P),int(2*v*P); X=np.stack(np.meshgrid(x-h+(np.arange(n)+.5)/P,z+v-(np.arange(m)+.5)/P),-1); J=[V.photo(X),V.game(X,np.zeros(n)+1.,g0),V.game(X,np.zeros(n)+1.,g1)]; o=Image.new('RGB',(3*n+16,m+16)); [o.paste(Image.fromarray(j),(q*(n+8),16)) for q,j in enumerate(J)]; d=ImageDraw.Draw(o); [d.text((q*(n+8)+3,2),'%s (%d,%d)'%(t,x,z),fill=(255,255,0)) for q,t in enumerate(('photo','today','new'))]; I.append(o)
o=Image.new('RGB',(max(i.width for i in I),sum(i.height+4 for i in I))); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[1],quality=88); print(o.size)
