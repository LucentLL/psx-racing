# the trace over the photo, frame V or strip: ovl.py V u0 u1 v0 v1 ppm out | S s0 s1 v0 v1 ppm out
import sys
from trace_brock import *
from trace_brock import _hw
import strip as ST
def draw(kind,a0,a1,v0,v1,ppm):
    if kind=='V6':
        import vz6; im=vz6.v6(a0,a1,v0,v1,ppm); f=lambda P: [((v-v0)*ppm,(a1-u)*ppm) for u,v in uv(P)]
    elif kind=='V': im=view(a0,a1,v0,v1,ppm); f=lambda P: [((v-v0)*ppm,(a1-u)*ppm) for u,v in uv(P)]
    else:
        W=_hw if kind=='H' else S
        im=ST.strip(W,a0,a1,v0,v1,ppm,6 if kind=='H' else 12); ss=np.arange(a0-30,a1+30,1.); Q,r=ST.frame(W,ss)
        def f(P):
            o=[]
            for p in np.atleast_2d(P):
                d=p-Q; k=np.argmin((d**2).sum(1)); t=np.array([-r[k][1],r[k][0]]); o.append(((d[k]@r[k]-v0)*ppm,(a1-ss[k]-d[k]@t)*ppm))
            return o
    d=ImageDraw.Draw(im)
    def poly(P,c,w=2): q=f(P); d.line(q+[q[0]],fill=c,width=w)
    for w in WALK: poly(w,(255,150,255),1)
    poly(MAIN,(255,40,40)); poly(CORNER,(255,40,40)); poly(RAMP,(255,120,40)); poly(SPLIT_END,(255,120,40)); poly(SOUTH,(255,40,40)); poly(HWS,(255,40,40)); poly(HWN,(255,40,40))
    for k,p in ARMS.items(): poly(p,(255,120,40))
    for k,p in ISL: poly(p,(60,255,60))
    for c,w,da,p in LINES: d.line(f(p),fill=(60,220,255) if c=='w' else (255,230,0),width=2 if da is None else 1)
    for p in BARS: d.line(f(p),fill=(0,120,255),width=4)
    for k,(u,v),a in ARROWS:
        x,y=f(V((u,v)))[0]; d.ellipse([x-5,y-5,x+5,y+5],outline=(255,0,255),width=2); d.text((x+6,y-6),k,fill=(255,0,255))
    for k,(s,v),a in SARROWS:
        x,y=f(Sf((s,v)))[0]; d.ellipse([x-5,y-5,x+5,y+5],outline=(255,0,255),width=2)
    return im
if __name__=='__main__':
    a=[float(x) for x in sys.argv[2:7]]; draw(sys.argv[1],*a).save(sys.argv[7],quality=90)
