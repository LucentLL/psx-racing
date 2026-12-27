import json,math,os,time,urllib.request
import numpy as np
from PIL import Image,ImageDraw,ImageFont
R=os.path.abspath(os.path.join(os.path.dirname(__file__),"..","..","..")).replace("\\","/")+"/"      # the repository
W=os.environ.get("PSX_MTN_WORK","").replace("\\","/").rstrip("/")+"/"     # a working folder outside it (photos, lidar heights, pictures): the photos are reference only
class Stage:
    def __init__(s,pre,cur=None):
        s.pre=pre; j=json.load(open(cur or R+f"Assets/PSXRacing/Resources/{pre}_stage.json")); s.j=j; s.lat0,s.lon0=j['lat0'],j['lon0']
        phi=math.radians(s.lat0); s.mLat=111132.92-559.82*math.cos(2*phi)+1.175*math.cos(4*phi); s.mLon=111412.84*math.cos(phi)-93.5*math.cos(3*phi)
        a=np.array(j['xyz']).reshape(-1,3); s.P=a[:,[0,2]]; s.y=a[:,1]; s.n=len(a)
        d=np.hypot(*(np.diff(s.P,axis=0).T)); s.s=np.concatenate([[0],np.cumsum(d)]); s.loop=bool(j.get('loop')); s.L=s.s[-1]+(np.linalg.norm(s.P[0]-s.P[-1]) if s.loop else 0)
        s.eP=np.vstack([s.P[-30:],s.P,s.P[:30]]) if s.loop else s.P; s.es=np.concatenate([s.s[-30:]-s.L,s.s,s.s[:30]+s.L]) if s.loop else s.s
    def at(s,m):
        m=np.asarray(m,float); x=np.interp(m,s.es,s.eP[:,0]); z=np.interp(m,s.es,s.eP[:,1]); return np.array([x,z]).T
    def right(s,m):
        a=s.at(np.asarray(m)-2.); b=s.at(np.asarray(m)+2.); t=b-a; t=t/np.linalg.norm(t,axis=-1,keepdims=True); return np.stack([t[...,1],-t[...,0]],-1)
    def ll(s,x,z): return s.lon0+x/s.mLon, s.lat0+z/s.mLat
last=[0.]
def fetch(st,x0,z0,x1,z1,ppm,out):
    if os.path.exists(out): return
    dt=time.time()-last[0]
    if dt<0.5: time.sleep(0.5-dt)
    W0,H0=int((x1-x0)*ppm),int((z1-z0)*ppm); a,b=st.ll(x0,z0),st.ll(x1,z1)
    u=f"https://services.nconemap.gov/secure/rest/services/Imagery/Orthoimagery_Latest/ImageServer/exportImage?bbox={a[0]},{a[1]},{b[0]},{b[1]}&bboxSR=4326&imageSR=4326&size={W0},{H0}&adjustAspectRatio=false&format=jpg&f=image"
    d=urllib.request.urlopen(urllib.request.Request(u,headers={"User-Agent":"map-reference"}),timeout=90).read(); last[0]=time.time()
    assert d[:3]==b"\xff\xd8\xff",d[:300]; open(out,'wb').write(d)
    open(W+'photos/COUNT.txt','a').write(os.path.basename(out)+'\n')
class Photo:
    def __init__(s,path,box): s.im=Image.open(path).convert('RGB'); s.x0,s.z0,s.x1,s.z1=box; s.kx=s.im.width/(s.x1-s.x0); s.kz=s.im.height/(s.z1-s.z0)
    def px(s,x,z): return (np.asarray(x)-s.x0)*s.kx,(s.z1-np.asarray(z))*s.kz
    def view(s,O,h,u0,u1,v0,v1,ppm):
        # frame: u along heading unit h=(hx,hz), v to the right of it; the picture has u running UP and v to the right
        w,H=int((v1-v0)*ppm),int((u1-u0)*ppm); r=(h[1],-h[0])
        def w2(px,py): v=v0+px/ppm; u=u1-py/ppm; return s.px(O[0]+h[0]*u+r[0]*v,O[1]+h[1]*u+r[1]*v)
        a=w2(0,0); b=w2(1,0); c=w2(0,1)
        co=(b[0]-a[0],c[0]-a[0],a[0],b[1]-a[1],c[1]-a[1],a[1])
        return s.im.transform((w,H),Image.AFFINE,co,Image.BICUBIC)
def grid(im,u0,u1,v0,v1,ppm,du=5,dv=2,col=(255,255,0),every=None):
    d=ImageDraw.Draw(im,'RGBA'); f=ImageFont.truetype('arial.ttf',15)
    k=math.ceil(u0/du)*du
    while k<=u1:
        y=(u1-k)*ppm; big=(k%(du*2)==0); d.line([(0,y),(im.width,y)],fill=col+((90 if big else 40),),width=1)
        if big: d.text((2,y-16),f"{k:g}",fill=(255,255,255),font=f,stroke_width=2,stroke_fill=(0,0,0))
        k+=du
    k=math.ceil(v0/dv)*dv
    while k<=v1:
        x=(k-v0)*ppm; d.line([(x,0),(x,im.height)],fill=(0,255,255,(120 if k==0 else 45)),width=1)
        if k%(dv*2)==0: d.text((x+2,2),f"{k:g}",fill=(0,255,255),font=f,stroke_width=2,stroke_fill=(0,0,0)); d.text((x+2,im.height/2),f"{k:g}",fill=(0,255,255),font=f,stroke_width=2,stroke_fill=(0,0,0))
        k+=dv
    return im
