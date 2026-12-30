# soft.py ZONE "U0 U1 V HALF" .. OUT [k=50 s=.12] : like strip3, for deep shadow: gray, noise smoothed by s meters (and 3 s along the road), contrast stretched to the local spread
import sys; A=[a for a in sys.argv[1:] if '=' not in a or ' ' in a]; kw=dict(a.split('=') for a in sys.argv[1:] if '=' in a and ' ' not in a); sys.argv=['x']
import strips as S,numpy as np; from scipy.ndimage import gaussian_filter as g; from PIL import Image,ImageDraw
K=float(kw.get('k',50)); s=float(kw.get('s',.12)); R=[]
for a in A[1:-1]:
    u0,u1,v,h=map(float,a.split()); im,D,px,_=S.row(A[0],'u',u0,u1,v,h,K,plain=True,grid=False); I=np.asarray(im.convert('RGB')).astype(float); L=g(I.mean(2),(s*K,s*K*float(kw.get('along',2)))); m=g(L,1.2*K); sd=np.sqrt(g((L-m)**2,2.5*K))+.6
    J=Image.fromarray(np.clip(105+(L-m)/sd*48,0,255).astype('u1')).convert('RGB'); D=ImageDraw.Draw(J)
    for u in range(int(np.ceil(u0/5))*5,int(u1)+1,5): x=(u-u0)*K; D.line([(x,0),(x,J.height)],fill=(0,120,120)); D.text((x+2,1),str(u),fill=(255,255,0),font=S.f)
    for t in range(int(np.ceil((v-h)/2))*2,int(v+h)+1,2): y=J.height/2-(t-v)*K; D.line([(0,y),(J.width,y)],fill=(0,90,90)); D.text((2,y-8),str(t),fill=(255,200,0),font=S.f)
    R.append(J)
W=max(i.width for i in R); O=Image.new('RGB',(W,sum(i.height+8 for i in R))); y=0
for i in R: O.paste(i,(0,y)); y+=i.height+8
O.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[-1],quality=92); print(O.size)
