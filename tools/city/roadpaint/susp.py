# susp.py OUT.jpg PLACE:LINE:U0:U1 .. : each traced line beside the photo: plain photo, small magenta ticks on both sides of the traced line every 2 m (not on the line)
import os,sys; A=sys.argv[1:]; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); sys.path.insert(0,'.')
import numpy as np,strips as S,paintzones as Z,paintplan as pp; from PIL import Image,ImageDraw,ImageEnhance
R=[]; K=float(os.environ.get('K','40')); H=float(os.environ.get('H','2'))
for a in A[1:]:
    n,l,u0,u1=a.split(':'); l=int(l); u0,u1=float(u0),float(u1); it=[i for i in pp.load(os.environ['PAINT_ZONES']+'/%s.txt'%n) if i['ln']==l][0]; fr=it['frame']; O,d,nn=Z.frame(fr); P=pp.smooth(it['xy'],1.,it.get('lam')); Q=np.c_[(P-O)@d,(P-O)@nn]; Q=Q[Q[:,0].argsort()]
    m=float(np.interp((u0+u1)/2,Q[:,0],Q[:,1])); sl=np.interp(u1,Q[:,0],Q[:,1])-np.interp(u0,Q[:,0],Q[:,1]); h=max(H,abs(sl)/2+1.2)
    im=S.row(fr,'u',u0,u1,m,h,K,plain=True,grid=False)[0].convert('RGB'); im=ImageEnhance.Contrast(ImageEnhance.Color(im).enhance(2)).enhance(1.4); D=ImageDraw.Draw(im)
    for u in np.arange(np.ceil(u0),u1,2):
        y=(m+h-np.interp(u,Q[:,0],Q[:,1]))*K; x=(u-u0)*K
        for s in(-1,1): D.line((x,y+s*.35*K,x,y+s*.6*K),fill=(255,0,255),width=2)
    D.text((4,4),'%s line %d %s u %.0f..%.0f v %.1f'%(fr,l,it['kind'],u0,u1,m),fill=(255,255,0)); R.append(im)
W=max(i.width for i in R); o=Image.new('RGB',(W,sum(i.height+6 for i in R))); y=0
for i in R: o.paste(i,(0,y)); y+=i.height+6
o.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[0],quality=92); print(o.size)
