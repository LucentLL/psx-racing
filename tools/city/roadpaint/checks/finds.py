# finds.py TILES LIST.tsv OUT_PREFIX [px a metre] [half] : the gate's finds as pairs photo | finished tile, ten a sheet, a red ring at the place
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont; g=V.tiles(); P=float(A[3]) if len(A)>3 else 9.; h=float(A[4]) if len(A)>4 else 22.; n=int(2*h*P); I=[]; F=ImageFont.truetype('arial.ttf',17)
for l in open(A[1],encoding='utf-8'):
    q=l.rstrip('\n').split('\t'); x,z=float(q[2]),float(q[3]); X=np.stack(np.meshgrid(x-h+(np.arange(n)+.5)/P,z+h-(np.arange(n)+.5)/P),-1)
    try: a=Image.fromarray(V.photo(X))
    except Exception as e: a=Image.new('RGB',(n,n),(60,0,0)); print(q[0],'no photo',repr(e)[:80])
    b=Image.fromarray(V.game(X,np.zeros(n)+1.,g)); o=Image.new('RGB',(2*n+4,n+22)); o.paste(a,(0,22)); o.paste(b,(n+4,22)); d=ImageDraw.Draw(o); d.text((4,1),'%s  %s  (%.0f, %.0f)  size %s  piece %s  %s'%(q[0],q[1],x,z,q[4],q[5],q[6] if len(q)>6 else ''),font=F,fill=(255,255,0))
    for off in(0,n+4): d.ellipse((off+n/2-26,22+n/2-26,off+n/2+26,22+n/2+26),outline=(255,60,60),width=2)
    I.append(o)
for s in range(0,len(I),10):
    J=I[s:s+10]; w,t=J[0].size; o=Image.new('RGB',(2*w+10,5*(t+6)))
    for k,i in enumerate(J): o.paste(i,((k%2)*(w+10),(k//2)*(t+6)))
    o.save('%s_%d.jpg'%(A[2],s//10),quality=90); print(o.size)
