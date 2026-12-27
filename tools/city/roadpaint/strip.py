# strip.py SIM out.jpg name:s0:s1 .. (env H half width, Q px/m) : along a chain (chains6.txt): photo above, the look build's road below, offsets from the map line marked
import sys,os; SIM,OUT=sys.argv[1:3]; LEGS=sys.argv[3:]; sys.argv=['x',SIM,'nodes']
src=open('ends6.py').read().split("G='C:/Users")[0]; exec(compile(src,'e','exec'))
sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city'); import mos, chain6 as K
from scipy.ndimage import map_coordinates as mc
h=float(os.environ.get('H',12)); q=int(os.environ.get('Q',16)); ft=ImageFont.truetype('arialbd.ttf',11); R=[]
for a in LEGS:
    nm,s0,s1=a.split(':'); s0,s1=float(s0),float(s1); _,P=K.chain(K.chains()[nm][1]); L=K.Line(P); W,H=int((s1-s0)*q),int(2*h*q); s=s0+(np.arange(W)+.5)/q; o=h-(np.arange(H)+.5)/q
    c,t=L.at(s); n=np.stack([-t[:,1],t[:,0]],1); X=c[None]+o[:,None,None]*n[None]; m=(X.reshape(-1,2).max(0)+X.reshape(-1,2).min(0))/2; sz=float(np.ptp(X.reshape(-1,2),axis=0).max())+4; N=int(sz*16)
    I=np.asarray(mos.pmos(m[0],m[1],sz,N)[0].convert('RGB')).astype(np.float32); cx,cy=(X[...,0]-m[0])*16+N/2-.5,N/2-(X[...,1]-m[1])*16-.5; B=np.stack([mc(I[:,:,k],[cy,cx],order=1) for k in range(3)],-1); B=np.clip((B/255)**.65*262,0,255)
    G=np.zeros((H,W,3)); best=np.full((H,W),1e9)
    for c in top:
        e=np.maximum(abs(X[...,0]-c[0]),abs(X[...,1]-c[1])); ok=(e<c[2]/2-1)&(c[2]+e/99<best-1e-6)
        if not ok.any(): continue
        g=np.asarray(Image.open(c[3]).convert('RGB')).astype(np.float32); z=g.shape[1]/c[2]; cx,cy=(X[...,0]-c[0])*z+g.shape[1]/2-.5,g.shape[0]/2-(X[...,1]-c[1])*z-.5
        G[ok]=np.stack([mc(g[:,:,k],[cy[ok],cx[ok]],order=1) for k in range(3)],-1); best[ok]=(c[2]+e/99)[ok]
    J=Image.fromarray(np.vstack([B,np.clip((G/255)**.6*262,0,255)]).astype('uint8')); D=ImageDraw.Draw(J)
    for y0 in (0,H):
        for g in np.arange(np.ceil(s0/10)*10,s1,10):
            x=(g-s0)*q; D.line([(x,y0),(x,y0+2*h*q)],fill=(120,120,0)); D.text((x+2,y0+1),'%d'%g,font=ft,fill=(255,255,0),stroke_width=2,stroke_fill=(0,0,0))
            for v in range(int(-h)+1,int(h)):
                y=y0+(h-v)*q; D.line([(x-4,y),(x+4,y)],fill=(255,255,0))
                if int(g/10)%2==0: D.text((x+6,y-6),'%s%d'%('L' if v>0 else 'R',abs(v)),font=ft,fill=(255,255,0),stroke_width=1,stroke_fill=(0,0,0))
    D.line([(0,H),(W,H)],fill=(255,255,255)); D.text((W//2-30,3),nm,font=ft,fill=(255,120,255),stroke_width=2,stroke_fill=(0,0,0)); R.append(J)
O=Image.new('RGB',(max(j.width for j in R),sum(j.height+6 for j in R))); y=0
for j in R: O.paste(j,(0,y)); y+=j.height+6
O.save(OUT,quality=88); print(O.size)
