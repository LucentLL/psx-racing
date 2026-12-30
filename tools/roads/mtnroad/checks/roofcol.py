# roofcol.py <out.png> : the colour class of every roof of roofs_brock.py, read off the photo (middle colour of the roof 3 ft in from its edge, sun and shade side together): red, green, brown, light, grey, dark
import sys,json,numpy as np; OUTP=sys.argv[1]; sys.argv=['x','x']; src=open('town_brock.py',encoding='utf-8').read(); exec(src.split('# ---- write')[0]); import colorsys; SH=(-.2,.75); C={}; ims=[]
for nm,kind,lev,P,G in B:
    g=G.buffer(-.9); g=g if g.area>8 else G.buffer(-.3); x0,z0,x1,z1=g.bounds; X,Z=np.meshgrid(np.arange(x0,x1,.25),np.arange(z0,z1,.25)); m=shapely.contains_xy(g,X.ravel(),Z.ravel()); im=np.asarray(ST.sample(st,X+SH[0],Z+SH[1],12)).reshape(-1,3)[m].astype(float); lum=im.mean(1); q=im[(lum>np.percentile(lum,35))]; r,gg,b=np.median(q,0); h,s,v=colorsys.rgb_to_hsv(r/255,gg/255,b/255); h*=360
    k='green' if 80<h<190 and s>.12 else 'red' if (h<18 or h>345) and s>.30 else 'brown' if h<50 and s>.13 or h>345 and s>.13 else 'light' if v>.72 else 'grey' if v>.42 else 'dark'
    C[nm]=(k,kind,lev,round(G.area),[int(r),int(gg),int(b)],round(h),round(s,2),round(v,2)); ims.append((nm,k,(int(r),int(gg),int(b))))
for n,c in C.items(): print(n,*c)
I=Image.new('RGB',(1100,40*((len(ims)+10)//11))); D=ImageDraw.Draw(I)
for i,(n,k,c) in enumerate(ims): x,y=i%11*100,i//11*40; D.rectangle([x,y,x+99,y+39],fill=c); D.text((x+3,y+3),n+' '+k,fill=(255,255,0))
I.save(OUTP); json.dump({n:c[0] for n,c in C.items()},open('_tmp/roofcol.json','w'))
