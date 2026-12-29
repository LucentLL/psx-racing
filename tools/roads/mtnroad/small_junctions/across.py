# across.py <stage> <m0> <m1> <step> [half=9] : the paved width beside the lap on the photo: brightness across the road averaged along 6 m, the steepest change on each side = pavement edge; and the yellow line's place
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from stages import *; import strip as ST
from sheets import SHIFT
from scipy.ndimage import gaussian_filter1d
pre=sys.argv[1]; st=Stage(pre); sh=SHIFT.get(pre,(-.5,1.5)); a,b,h=map(float,sys.argv[2:5]); H=float(sys.argv[5]) if len(sys.argv)>5 else 9.
for m in np.arange(a,b+.1,h):
    s=np.arange(m-3,m+3,.1); v=np.arange(-H,H+.01,.08); P,r=ST.frame(st,s); X=P[:,None,0]+r[:,None,0]*v+sh[0]; Z=P[:,None,1]+r[:,None,1]*v+sh[1]; I=ST.sample(st,X,Z,12).astype(float)
    R,G,B=(np.median(I[...,k],0) for k in range(3)); sat=gaussian_filter1d(R-B,2); lum=gaussian_filter1d((R+G+B)/3,2)      # asphalt is grey (R-B small), ground is brown or green
    mid=np.abs(v)<2; g=np.median(sat[mid]); y=v[mid][(R-B)[mid].argmax()]; n=np.abs(np.gradient(sat,v)); e=[]
    for sg in(-1,1):
        k=(sg*v>2.2); q=np.where(k&(np.abs(sat-g)>12))[0]; q=q if sg>0 else q[::-1]; e.append(v[q[0]] if len(q) else np.nan)
    print('%d: %.1f .. %.1f  yellow %.1f (%.0f)'%(m,e[0],e[1],y,(R-B)[mid].max()-g),end=' | ')
print()
