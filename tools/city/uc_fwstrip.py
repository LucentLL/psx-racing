# uc/fwstrip.py PLACEFILE OUT piece,piece,.. : a freeway laid out straight from the photo (left to right = with the traffic, up = left), the place file's yellow line and right edge line as magenta ticks.
# Reads the solid edge lines every 25 m from the photo itself (mean contrast along 25 m) beside the file and the survey -> OUT.tsv; OUT.png 0.5 m a pixel along, 0.08 m across, 1000 m a row.
import sys,os,numpy as np; sys.path[:0]=['uc',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\pysite",r'D:\Claude Code\wt\ground\tools\city']
from chainsee import rd,k; from photo_to_city import city_to_photo; import ph; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates as mc,gaussian_filter1d as g1; import county_pavement as cp,shapely; from shapely.ops import unary_union
FN,O,CH=sys.argv[1:4]; P=rd(FN); q=[]; mid=[]; nl=[]; pc=[]; PS=[]; s0=0.
U=np.arange(-17,17,.08); DS=.5
for e in map(int,CH.split(',')):
    p=np.asarray(k.P[e],float); s=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; T=np.arange(0,s[-1],DS); v=P.get((e,2)); g=lambda t:np.c_[np.interp(t,s,p[:,0]),np.interp(t,s,p[:,1])]
    a=g(T); t=g(np.minimum(T+4,s[-1]))-g(np.maximum(T-4,0)); t/=np.hypot(*t.T)[:,None]; q.append(np.c_[a,-t[:,1],t[:,0]]); mid.append(np.interp(T,v[:,0],v[:,1]) if v is not None else 0*T); nl.append(np.full(len(T),k.E[e][5])); pc.append(np.full(len(T),e)); PS.append(T)
q=np.concatenate(q); mid=np.concatenate(mid); nl=np.concatenate(nl); pc=np.concatenate(pc); PS=np.concatenate(PS); n=len(q); N=np.c_[g1(q[:,2],8),g1(q[:,3],8)]; N/=np.hypot(*N.T)[:,None]
IM=np.zeros((len(U),n,3),np.uint8); H=45.; Z=1000; st=int(50/DS)
for i in range(0,n,st):
    j=min(n,i+st); c=q[(i+j)//2,:2]; X,Y=city_to_photo(*c); im,_=ph.crop(X,Y,H,Z); a=np.asarray(im.convert('RGB')).astype(float)
    V=q[i:j,None,:2]+N[i:j,None,:]*U[None,:,None]; px=(V[...,0]-c[0]+H)/(2*H)*Z-.5; py=(H-(V[...,1]-c[1]))/(2*H)*Z-.5
    for b in range(3): IM[::-1,i:j,b]=mc(a[...,b],[py,px],order=1,mode='nearest').T
gray=IM[::-1].astype(float).mean(2); hp=gray-g1(gray,8,axis=0)   # rows = U
G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); out=[]; ft=3.28084
for i in range(0,n,int(25/DS)):
    w=slice(max(0,i-25),i+25); hh=nl[i]*1.8288; f=(mid[i]+hh,mid[i]-hh); m=np.median(hp[:,w],axis=1); m=g1(m,1)   # median: a dashed line (10 ft in 40) does not count
    r=[]
    for y in f:
        z=(U>y-3.2)&(U<y+3.2); u=U[z]; v=m[z]; o=[a for a in range(1,len(v)-1) if v[a]>=v[a-1] and v[a]>v[a+1] and v[a]>max(3.,.5*v.max())]
        r.append(' '.join('%.1f'%((u[a]-y)*ft) for a in o) or '-')
    c=q[i,:2]; L=shapely.LineString([c-N[i]*17,c+N[i]*17]); B=[x for sf,_,x in G.query(c[0]-20,c[1]-20,c[0]+20,c[1]+20) if sf!='Sidewalk']; sv=(np.nan,np.nan)
    if B:
        x=L.intersection(unary_union([b.buffer(.05) for b in B])); d=[y for y in getattr(x,'geoms',[x]) if y.geom_type=='LineString' and y.length>5 and y.distance(shapely.Point(c+N[i]*mid[i]))<1]
        if d: z=[float((np.array(p)-c)@N[i]) for p in max(d,key=lambda y:y.length).coords]; sv=(max(z),min(z))
    out.append('%d\t%d\t%.0f\t%.0f\t%.0f\t%d\t%.1f\t%s\t%s\t%.1f\t%.1f\n'%(i*DS,pc[i],PS[i],c[0],c[1],nl[i],mid[i]*ft,r[0],r[1],(sv[0]-f[0])*ft,(f[1]-sv[1])*ft))
open(O+'.tsv','w').write('m\tpiece\ts\tx\tz\tlanes\tfile_mid_ft\tphoto_yellow_minus_file_ft\tphoto_right_minus_file_ft\tleft_shoulder_survey_ft\tright_shoulder_survey_ft\n'+''.join(out))
W=2000; rows=(n+W-1)//W; im=Image.new('RGB',(W,rows*(len(U)+22)),'white'); dr=ImageDraw.Draw(im); fo=ImageFont.truetype('arial.ttf',16)
for r in range(rows):
    y0=r*(len(U)+22)+22; im.paste(Image.fromarray(IM[:,r*W:(r+1)*W]),(0,y0))
    for i in range(r*W,min(n,(r+1)*W),40):
        for y in (mid[i]+nl[i]*1.8288,mid[i]-nl[i]*1.8288): yy=y0+(U[-1]-y)/.08; dr.line([i-r*W,yy,i-r*W+9,yy],fill=(255,0,220),width=2)
    for i in range(r*W,min(n,(r+1)*W),200): dr.text((i-r*W,y0-20),'%d m  %d @%d'%(i*DS,pc[i],PS[i]),fill='black',font=fo)
im.save(O+'.png'); print(im.size,n*DS,'m')
