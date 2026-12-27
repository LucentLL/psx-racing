import sys
from stages import *; import strip as ST
from lib import grid
st=Stage('gap'); SHF=(-.69,1.30)
if __name__=='__main__':
    s0,n,out=float(sys.argv[1]),int(sys.argv[2]),sys.argv[3]; L=float(sys.argv[4]) if len(sys.argv)>4 else 150; ppm=8
    ims=[]
    for k in range(n): a=s0+k*L; ims.append(grid(ST.strip(st,a,a+L,-24,16,ppm,12,SHF),a,a+L,-24,16,ppm,du=10,dv=2))
    o=Image.new('RGB',(sum(i.width+8 for i in ims),ims[0].height),(255,0,255)); x=0
    for i in ims: o.paste(i,(x,0)); x+=i.width+8
    o.save(out,quality=88); print(o.size)
