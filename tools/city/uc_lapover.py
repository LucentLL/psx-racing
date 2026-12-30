# uc/lapover.py TILES LAP.npy|x,z;x,z.. STEP HALF OUT_PREFIX [FROM TO] : the baked road laid over the photo, end to end: magenta = edge of the baked asphalt, cyan = its lines and arrows. 8 frames a sheet, number = meters along the lap.
import sys,os,math,numpy as np; os.environ['SIG']='1'; sys.path[:0]=[r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import seat,ph; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import binary_opening as bop,binary_dilation as dil,binary_erosion as ero,binary_closing as bcl
D,LP,st,H,O=sys.argv[1],sys.argv[2],float(sys.argv[3]),float(sys.argv[4]),sys.argv[5]; a_,b_=(float(sys.argv[6]),float(sys.argv[7])) if len(sys.argv)>7 else (0,1e9)
L=np.load(LP)[:,:2] if LP.endswith('.npy') else np.array([list(map(float,q.split(','))) for q in LP.split(';')]); s=np.r_[0,np.cumsum(np.hypot(*np.diff(L,axis=0).T))]; Z=900; F=[]; fo=ImageFont.truetype('arial.ttf',26); n0=0
def flush(F,n):
    W=Image.new('RGB',(4*640+30,2*640+10),'white')
    for i,f in enumerate(F): W.paste(f.resize((640,640),Image.LANCZOS),((i%4)*650,(i//4)*650))
    W.save('%s_%02d.png'%(O,n))
for d in (np.arange(0,s[-1],st) if LP.endswith('.npy') else s):
    if not a_<=d<=b_: continue
    x,z=np.interp(d,s,L[:,0]),np.interp(d,s,L[:,1]); im,_=ph.crop(*city_to_photo(x,z),H,Z)
    try:
        T,C,K,U,X,n=seat.scene([D],x,z,H+10); k=(K!=6)&(K!=20)&(K!=21)&(K!=8)|((K==20)&(C[:,0]>150)); y=seat.ground_y(T,K,x,z); b=np.asarray(seat.view(T[k],C[k],K[k],U[k],X[k],n,np.array([x,y+600.,z-.01]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(H/600.))).convert('RGB')).astype(int)
        r,g,bl=b[...,0],b[...,1],b[...,2]; asp=(bl-r>=4)&(r>90)&(r<160)&(g-r<14); lit=(r>165)&(abs(g-r)<14); fine=lit&~bop(lit,np.ones((9,9))); near=dil(asp,np.ones((5,5))); paint=fine&near&(dil(asp,np.ones((13,3)))&dil(asp,np.ones((3,13)))); road=bcl(asp|paint,np.ones((3,3))); road=bop(road,np.ones((7,7))); e=road&~ero(road,np.ones((3,3))); q=np.asarray(im.convert('RGB')).copy(); q[paint]=(0,255,255); q[e]=(255,0,220); im=Image.fromarray(q)
    except ValueError: pass
    dr=ImageDraw.Draw(im); dr.rectangle([0,0,250,32],fill='black'); dr.text((4,2),'%d m  %d,%d'%(d,x,z),fill='yellow',font=fo); F.append(im)
    if len(F)==8: flush(F,n0); n0+=1; F=[]
if F: flush(F,n0); n0+=1
print(n0,'sheets')
