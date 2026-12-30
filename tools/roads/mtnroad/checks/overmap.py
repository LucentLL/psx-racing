# overmap.py <file.json> <stage> <out.jpg> <x,z | lap metre> <w> <h> <ppm> : the photo | the same with what is laid drawn over it (walk blue, curb orange, asphalt edge white, land green, rails red, yellow and white paint)
import sys,json,numpy as np; A=sys.argv[:]; sys.argv=['x',A[2]]; from stages import *; import strip as ST,shapely; from sheets import SHIFT
st=Stage(A[2]); SH=SHIFT.get(A[2],(-.5,1.5)); d=json.load(open(A[1])); c=np.array([float(x) for x in A[4].split(',')]) if ',' in A[4] else st.at(np.array([float(A[4])]))[0]; w,h,P=map(float,A[5:8]); x0=c[0]-w/2; z1=c[1]+h/2
X,Z=np.meshgrid(np.arange(x0,x0+w,1/P),np.arange(z1,z1-h,-1/P)); im=Image.fromarray(ST.sample(st,X+SH[0],Z+SH[1],12)); b=im.copy(); g=ImageDraw.Draw(b,'RGBA'); p=lambda a:((a[0]-x0)*P,(z1-a[1])*P); box=shapely.box(x0,z1-h,x0+w,z1); COL=dict(verge=(60,220,60),floor=(20,120,20),asphalt=(255,255,255),curb=(255,140,0),walk=(60,160,255),gutter=(200,200,120),yellow=(255,230,0),white=(255,255,255),median=(60,220,160),gravel=(200,150,100),ramp=(255,60,200),concrete=(150,150,255))
for m,col in COL.items():
    T=[np.array(q['v'],float).reshape(-1,3)[np.array(q['t'],int)].reshape(-1,3,3)[:,:,[0,2]] for q in d['parts'] if q['m']==m and len(q['t'])]
    if not T: continue
    T=np.concatenate(T); T=T[(np.abs(T.mean(1)-c)<np.array([w,h])/2+6).all(1)]
    if not len(T): continue
    U=shapely.union_all(shapely.buffer(shapely.polygons(T),.004)).intersection(box)
    for q in getattr(U,'geoms',[U]):
        if q.geom_type!='Polygon': continue
        for r in [q.exterior,*q.interiors]: g.line([p(a) for a in r.coords],fill=col+(255,),width=1 if m in('verge','floor') else 2)
for f in d['fences']: g.line([p(a) for a in np.array(f['p']).reshape(-1,2)],fill=(255,0,0,255) if f['kind']=='rail' else (255,0,255,255),width=2)
for r in d['roads']: g.line([p(a) for a in np.array(r['xz']).reshape(-1,2)],fill=(0,255,255,255))
s=np.arange(0,float(st.s[-1]),10.); L=st.at(s)
for a,q in zip(s,L):
    if (np.abs(q-c)<np.array([w,h])/2).all(): u=p(q); g.ellipse([u[0]-2,u[1]-2,u[0]+2,u[1]+2],fill=(255,0,0,255)); g.text((u[0]+4,u[1]-5),'%d'%a,fill=(255,80,80))
v=im.width<im.height*1.6; o=Image.new('RGB',(im.width*2+6,im.height) if v else (im.width,im.height*2+6)); o.paste(im,(0,0)); o.paste(b,(im.width+6,0) if v else (0,im.height+6)); o.save(A[3],quality=90); print(o.size)
