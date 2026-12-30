# whole.py SIM ZONE out.jpg [u0 u1 v0 v1 q] : photo above | the look build's road below, in the place's frame (u to the right)
import sys,os; A=sys.argv; SIM,z,OUT=A[1:4]; AA=[float(x) for x in (A[4:9] or (-100,100,-50,50,9))]; ZN=z; sys.argv=['x',SIM,'nodes']
src=open('ends6.py').read().split("G='C:/Users")[0]; exec(compile(src,'e','exec'))
sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city'); import mos
from scipy.ndimage import map_coordinates as mc
u0,u1,v0,v1,q=AA; O,d,n=Z.frame(ZN); W,H=int((u1-u0)*q),int((v1-v0)*q); u=u0+(np.arange(W)+.5)/q; v=v1-(np.arange(H)+.5)/q; X=O+u[None,:,None]*d+v[:,None,None]*n; m=X.reshape(-1,2).mean(0); sz=float(np.ptp(X.reshape(-1,2),axis=0).max())+4; N=int(sz*13)
im,_=mos.pmos(m[0],m[1],sz,N); I=np.asarray(im.convert('RGB')).astype(np.float32); cx,cy=(X[...,0]-m[0])*13+N/2-.5,N/2-(X[...,1]-m[1])*13-.5; B=np.stack([mc(I[:,:,k],[cy,cx],order=1) for k in range(3)],-1); B=np.clip((B/255)**.6*262,0,255)
G=np.zeros((H,W,3)); best=np.full((H,W),1e9)
for c in top:
    e=np.maximum(abs(X[...,0]-c[0]),abs(X[...,1]-c[1])); ok=(e<c[2]/2-1)&(e/c[2]<best-1e-6)
    if not ok.any(): continue
    g=np.asarray(Image.open(c[3]).convert('RGB')).astype(np.float32); s=g.shape[1]/c[2]; cx,cy=(X[...,0]-c[0])*s+g.shape[1]/2-.5,g.shape[0]/2-(X[...,1]-c[1])*s-.5
    G[ok]=np.stack([mc(g[:,:,k],[cy[ok],cx[ok]],order=1) for k in range(3)],-1); best[ok]=(e/c[2])[ok]
O2=np.vstack([B,np.full((6,W,3),255.),np.clip((G/255)**.65*255,0,255)]); J=Image.fromarray(O2.astype('uint8')); D=ImageDraw.Draw(J); ft=ImageFont.truetype('arialbd.ttf',13)
for y0 in (0,H+6):
    for g in range(int(np.ceil(u0/10)*10),int(u1)+1,10): D.line([((g-u0)*q,y0),((g-u0)*q,y0+7)],fill=(0,255,255)); D.text(((g-u0)*q+2,y0),str(g),font=ft,fill=(255,255,0),stroke_width=2,stroke_fill=(0,0,0))
    for g in range(int(np.ceil(v0/10)*10),int(v1)+1,10): D.line([(0,y0+(v1-g)*q),(8,y0+(v1-g)*q)],fill=(0,255,255)); D.text((10,y0+(v1-g)*q-7),str(g),font=ft,fill=(255,255,0),stroke_width=2,stroke_fill=(0,0,0))
J.save(OUT,quality=88); print(J.size)
