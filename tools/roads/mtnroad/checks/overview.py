# overview.py <file.json> <out.jpg> <s0> <half width> <px/m> <L> [plain] : roofview's piece of the photo and, beside it, the same with the outlines of what the file lays: asphalt green, gutter/curb cyan, walk/ramp orange, white lines red, yellow magenta, bays white
import sys; A=sys.argv[:]; sys.argv=['x','brock']
from stages import *; import strip as ST,json,shapely; from roofview import rframe
st=Stage('brock'); d=json.load(open(A[1])); s0,h,p,L=map(float,A[3:7]); o,u,v=rframe(st,s0,L)
U,V=np.meshgrid(np.arange(L,0,-1/p),np.arange(-h,h,1/p),indexing='ij'); im=Image.fromarray(ST.sample(st,o[0]+U*u[0]+V*v[0]-.2,o[1]+U*u[1]+V*v[1]+.75,12)); a=im.copy(); D=ImageDraw.Draw(a)
q=lambda P:[(float(((z-o)@v+h)*p),float((L-(z-o)@u)*p)) for z in np.asarray(P)]; box=shapely.Polygon([o+u*i*L+v*j*h for i,j in((0,-1),(1,-1),(1,1),(0,1))])
C={'asphalt':(60,255,60),'gutter':(0,220,255),'curb':(0,220,255),'walk':(255,160,0),'ramp':(255,220,0),'white':(255,30,30),'yellow':(255,0,255),'gravel':(200,160,90)}
for m,c in C.items():
    G=[]
    for r in d['parts']:
        if r['m']==m and len(r['t']): T=np.array(r['v'],float).reshape(-1,3)[np.array(r['t'],int).reshape(-1,3)][:,:,[0,2]]; g=shapely.polygons(T); G.append(g[shapely.intersects(g,box)])
    if not G: continue
    g=shapely.union_all(shapely.buffer(np.concatenate(G),.01)).buffer(-.008)
    for k in getattr(g,'geoms',[g]):
        if k.geom_type=='Polygon' and k.area>.05:
            for R in[k.exterior,*k.interiors]: D.line(q(np.array(R.coords)),fill=c,width=2 if m!='white' else 1)
B=json.load(open('main/brock_town.json'))
for b in B['buildings']: R=np.array(b['xz']).reshape(-1,2); D.line(q(np.r_[R,R[:1]]),fill=(255,90,200),width=2)
for x,z,t in np.array(B['cars']).reshape(-1,3): f=np.array([np.sin(np.radians(t)),np.cos(np.radians(t))]); r=np.array([f[1],-f[0]]); D.polygon(q([np.array([x,z])+f*i*2.4+r*j*.9 for i,j in((1,1),(1,-1),(-1,-1),(-1,1))]),outline=(255,255,0))
for w in((im,a)):
    e=ImageDraw.Draw(w)
    for s in range(int(-(-s0//10)*10),int(s0+L)+1,10): e.text((2,(s0+L-s)*p),str(s),fill=(255,255,0)); e.line([(0,(s0+L-s)*p),(12,(s0+L-s)*p)],fill=(255,255,0))
    for k in range(int(-h//10*10),int(h)+1,10): e.text(((k+h)*p,2),str(k),fill=(0,255,255)); e.line([((k+h)*p,0),((k+h)*p,10)],fill=(0,255,255))
O=Image.new('RGB',(im.width*2+6,im.height)); O.paste(im,(0,0)); O.paste(a,(im.width+6,0)); O.save(A[2],quality=90); print(O.size)
