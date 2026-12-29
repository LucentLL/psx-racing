# phsq.py OUT HALF PX x,z .. : the overhead photo round city points, north up, side by side (4 a row), the same squares as tilepaint.py
import sys; A=sys.argv[1:]; sys.argv=['x']; import mos; from PIL import Image,ImageDraw,ImageEnhance
H=float(A[1]); W=int(A[2]); S=A[3:]; n=4; im=Image.new('RGB',(n*(W+6),((len(S)+n-1)//n)*(W+6)))
for i,s in enumerate(S):
    x,z=map(float,s.split(',')); q,c=mos.pmos(x,z,2*H,W); q=ImageEnhance.Contrast(q.convert('RGB').resize((W,W))).enhance(1.3); ImageDraw.Draw(q).text((4,4),'%s photo %.0f %%'%(s,100*float(c)),fill=(255,255,0)); im.paste(q,(i%n*(W+6),i//n*(W+6)))
im.save(A[0],quality=92); print(im.size)
