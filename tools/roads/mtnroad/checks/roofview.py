# roofview.py <stage> <out.jpg> <s0> [halfwidth] [ppm] [L] : an UNBENT piece of the stored photo, turned so that the road from lap metre s0 to s0+L runs up; 10 m grid (up: s0 + metres, across: metres right). rframe(st,s0) gives the same frame for the roofs read from it
import sys
def rframe(st,s0,L=110.):
    import numpy as np
    P=st.at(np.array([s0,s0+L])); u=(P[1]-P[0])/np.linalg.norm(P[1]-P[0]); return P[0],u,np.array([u[1],-u[0]])
if __name__=='__main__':
    A=sys.argv[:]; sys.argv=['x',A[1]]
    from stages import *; import strip as ST
    st=Stage(A[1]); s0=float(A[3]); h=float(A[4]) if len(A)>4 else 52; p=float(A[5]) if len(A)>5 else 9; L=float(A[6]) if len(A)>6 else 110
    SH=(-.2,.75) if A[1]=='brock' else (0,0); o,u,v=rframe(st,s0,L)
    U,V=np.meshgrid(np.arange(L,0,-1/p),np.arange(-h,h,1/p),indexing='ij'); im=Image.fromarray(ST.sample(st,o[0]+U*u[0]+V*v[0]+SH[0],o[1]+U*u[1]+V*v[1]+SH[1],12)); d=ImageDraw.Draw(im,'RGBA')
    for s in range(int(-(-s0//10)*10),int(s0+L)+1,10):
        y=(s0+L-s)*p; d.line([(0,y),(im.width,y)],fill=(255,255,0,110 if s%50 else 220)); d.text((2,y+1),str(s),fill=(255,255,0,255))
    for q in range(int(-h//10*10),int(h)+1,10):
        x=(q+h)*p; d.line([(x,0),(x,im.height)],fill=(0,255,255,110 if q else 255)); d.text((x+2,2),str(q),fill=(0,255,255,255))
    im.save(A[2],quality=88); print(im.size)
