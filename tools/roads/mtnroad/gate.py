# strips for the gate sheet: photo | read | game from above (tiles) in the straightened frame of the race line, race runs left to right
import sys,glob,re
from trace_brock import *
import strip as ST, ovl
from PIL import Image,ImageDraw,ImageFont
SH=np.array([-0.20,0.75])
class Tiles:
    def __init__(s,d):
        s.t={}
        for f in glob.glob(d+'/mtn_top_*.jpg'): x,z=re.findall(r'mtn_top_(-?\d+)_(-?\d+)',f)[0]; s.t[(int(x),int(z))]=np.asarray(Image.open(f).convert('RGB'))
    def sample(s,X,Z,ppm=8):
        o=np.zeros(X.shape+(3,),np.uint8)
        for (x0,z0),a in s.t.items():
            m=(X>=x0)&(X<x0+200)&(Z>=z0)&(Z<z0+200); px=((X-x0)*ppm).astype(int).clip(0,a.shape[1]-1); py=((z0+200-Z)*ppm).astype(int).clip(0,a.shape[0]-1); o[m]=a[py[m],px[m]]
        return o
def game(T,s0,s1,v0,v1,ppm):
    ss=np.arange(s1,s0,-1/ppm); vv=np.arange(v0,v1,1/ppm); P,r=ST.frame(S,ss); X=P[:,None,0]+r[:,None,0]*vv[None]-SH[0]; Z=P[:,None,1]+r[:,None,1]*vv[None]-SH[1]
    return Image.fromarray(T.sample(X,Z))
flat=lambda im: im.transpose(Image.ROTATE_270)   # the race to the right, its left side on top
if __name__=='__main__':
    T=Tiles(sys.argv[1]); s0,s1=float(sys.argv[2]),float(sys.argv[3]); ppm=5.
    a=flat(ST.strip(S,s0,s1,-34,34,ppm,12)); b=flat(game(T,s0,s1,-34,34,ppm)); o=Image.new('RGB',(a.width,a.height+b.height+6)); o.paste(a,(0,0)); o.paste(b,(0,a.height+6)); o.save(sys.argv[4],quality=88); print(o.size)
