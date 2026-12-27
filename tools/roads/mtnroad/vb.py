# the Valley Boulevard frame: u metres along the straight (0 at route metre 8140), v metres right of it
from lib import *
S=Stage('brock')
O=S.at(8140.); e=S.at(8285.)-S.at(7985.); L=np.linalg.norm(e); h=e/L; r=np.array([h[1],-h[0]])
T={'T1':(620,-850,800,-640),'T2':(690,-660,870,-450),'T3':(740,-470,920,-260),'T4':(790,-280,970,-120)}
def uv(p): d=np.asarray(p)-O; return np.stack([d@h,d@r],-1)
def xz(q): q=np.asarray(q); return O+np.outer(q[...,0].ravel(),h).reshape(q.shape)+np.outer(q[...,1].ravel(),r).reshape(q.shape)
ph={}
def photo(k):
    if k not in ph: fetch(S,*T[k][:2],*T[k][2:],12,W+f'photos/vb_{k}.jpg'); ph[k]=Photo(W+f'photos/vb_{k}.jpg',T[k])
    return ph[k]
SHIFT=np.array([0.,0.])   # photo minus map, metres (dx,dz)
def view(u0,u1,v0,v1,ppm):
    # composed out of the four pictures
    out=None
    for k in T:
        im=photo(k).view(O+SHIFT,h,u0,u1,v0,v1,ppm)
        a=np.asarray(im)
        if out is None: out=a.copy()
        else: m=(out.sum(2)==0); out[m]=a[m]
    return Image.fromarray(out)
if __name__=='__main__':
    import sys
    a=[float(x) for x in sys.argv[1:6]]; im=view(*a); im.save(sys.argv[6].replace('.jpg','_plain.jpg'),quality=92); im=grid(im,*a); print(im.size)
    d=ImageDraw.Draw(im); q=uv(S.P[1960:2130]); d.line([((v-a[2])*a[4],(a[1]-u)*a[4]) for u,v in q],fill=(255,60,60),width=1); im.save(sys.argv[6],quality=92)
