# shades.py OUT.jpg RPX name:from:lo:hi .. : as shade.py, one row of 1600 px per place, several places in one picture ('p' in front of the name = plain photo)
import sys,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,street as St,numpy as np,roadline as RL,frames as FR; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import gaussian_filter as GF,median_filter as MF,zoom
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); PX=float(A[1]); V.PX=PX; F=ImageFont.truetype('arialbd.ttf',12); rows=[]
for a in A[2:]:
    n,g,lo,hi=a.split(':'); g,lo,hi=float(g),float(lo),float(hi); plain=n[0]=='='; n=n.lstrip('='); Q,K=FR.line(c,CH,P,n)
    gg=np.arange(K[0],K[-1]+1e-6,1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,K[0],K[-1]))-RL.at(Q,K,np.clip(gg-15,K[0],K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]; f=lambda s,Z:np.c_[np.interp(s,gg,Z[:,0]),np.interp(s,gg,Z[:,1])]; H=int((hi-lo)*PX)
    st=g+(np.arange(1600)+.5)/PX; y=hi-(np.arange(H)+.5)/PX; X=f(st,MM)[None]+f(st,NN)[None]*y[:,None,None]; R=np.asarray(V.photo(X)).astype(float)[...,:3]
    if plain: im=Image.fromarray(R.clip(0,255).astype(np.uint8))
    else:
        L=R.mean(-1); s=L[::6,::6]; b=zoom(GF(MF(s,int(PX*1.1/6*2)|1),2),(L.shape[0]/s.shape[0],L.shape[1]/s.shape[1]),order=1); b=b[:L.shape[0],:L.shape[1]]; b=np.pad(b,((0,L.shape[0]-b.shape[0]),(0,L.shape[1]-b.shape[1])),mode='edge')
        d=GF(L,(1.2,3))-b; k=GF(np.abs(d).clip(0,25),40)+1.2; im=Image.fromarray(np.clip(110+45*d/k,0,255).astype(np.uint8)).convert('RGB')
    D=ImageDraw.Draw(im)
    for m in range(int(np.ceil(g/5)*5),int(g+1600/PX)+1,5): D.line([((m-g)*PX,0),((m-g)*PX,6)],fill=(255,255,0)); D.text(((m-g)*PX+2,0),str(m),fill=(255,255,0),font=F)
    for m in range(int(np.ceil(lo)),int(hi)+1): D.line([(0,(hi-m)*PX),(5 if m%5 else 14,(hi-m)*PX)],fill=(255,255,0)); m%5==0 and D.text((15,(hi-m)*PX-6),str(m),fill=(255,255,0),font=F)
    D.text((1440,2),n,fill=(255,255,0),font=F); rows+=[np.asarray(im),np.zeros((6,1600,3),np.uint8)]
O=np.concatenate(rows); Image.fromarray(O).save(A[0],quality=88); print(A[0],O.shape)
