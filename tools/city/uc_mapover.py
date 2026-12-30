# uc/mapover.py DATA TILES|- OUT HALF x,z x,z .. : photo with OUR street map on it: yellow = piece (number, dots at its ends), magenta = edge of the baked asphalt. 6 frames a sheet, 3 x 2.
import sys,os,math,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import seat,ph,streetfile as F; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import binary_opening as bop,binary_dilation as dil,binary_erosion as ero,binary_closing as bcl
K,D,O,H=sys.argv[1],sys.argv[2],sys.argv[3],float(sys.argv[4]); k=F.Kit(K); Z=840; fo=ImageFont.truetype('arial.ttf',20); fs=ImageFont.truetype('arialbd.ttf',17); Fm=[]
BB=[(np.asarray(p,float)[:,0].min(),np.asarray(p,float)[:,0].max(),np.asarray(p,float)[:,1].min(),np.asarray(p,float)[:,1].max()) for p in k.P]
for q in sys.argv[5:]:
    x,z=map(float,q.split(',')); im,_=ph.crop(*city_to_photo(x,z),H,Z); im=im.convert('RGB')
    if D!='-':
        try:
            T,C,M,U,X,n=seat.scene([D],x,z,H+10); w=(M!=6)&(M!=20)&(M!=21)&(M!=8)|((M==20)&(C[:,0]>150)); y=seat.ground_y(T,M,x,z); b=np.asarray(seat.view(T[w],C[w],M[w],U[w],X[w],n,np.array([x,y+600.,z-.01]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(H/600.))).convert('RGB')).astype(int)
            r,g,bl=b[...,0],b[...,1],b[...,2]; asp=(bl-r>=4)&(r>90)&(r<160)&(g-r<14); lit=(r>165)&(abs(g-r)<14); fine=lit&~bop(lit,np.ones((9,9))); road=bcl(asp|(fine&dil(asp,np.ones((5,5)))),np.ones((3,3))); road=bop(road,np.ones((7,7))); e=road&~ero(road,np.ones((3,3))); a=np.asarray(im).copy(); a[e]=(255,0,220); im=Image.fromarray(a)
        except ValueError: pass
    d=ImageDraw.Draw(im); px=lambda p:((p[0]-x+H)/(2*H)*Z,(H-(p[1]-z))/(2*H)*Z)
    for i,p in enumerate(k.P):
        if BB[i][1]<x-H or BB[i][0]>x+H or BB[i][3]<z-H or BB[i][2]>z+H: continue
        v=[px(c) for c in np.asarray(p,float)]; d.line(v,fill=(255,230,0),width=2); 
        for c in (v[0],v[-1]): d.ellipse([c[0]-4,c[1]-4,c[0]+4,c[1]+4],outline=(255,60,0),width=2)
        s=[c for c in np.asarray(p,float) if abs(c[0]-x)<H-4 and abs(c[1]-z)<H-4]
        if len(p)==2 or not s: s=[(np.asarray(p[0],float)+np.asarray(p[-1],float))/2]
        c=px(s[len(s)//2]); 
        if 0<c[0]<Z-40 and 0<c[1]<Z-20: d.text((c[0]+3,c[1]-9),str(i),fill=(0,255,255),font=fs,stroke_width=2,stroke_fill='black')
    if os.environ.get('NEWS'):      # the new streets with their edges, from uc/set9s.json
        import json
        for nm,v in json.load(open(os.environ['NEWS']))['streets'].items():
            q=np.asarray(k.P[v['piece']],float); h,kn=k.lrec(k.lane['laneplan'][0][v['piece']],k.L(v['piece'])); S_,a_=kn; c_=F.cum(q); ss=np.arange(0,c_[-1],1.); X=np.array([F.at(q,t) for t in ss]); d_=np.gradient(X,axis=0); d_/=np.hypot(*d_.T)[:,None]; nn=np.c_[-d_[:,1],d_[:,0]]
            for j in(0,1): w_=np.interp(ss,S_,a_[:,j]/100.); E_=X+nn*w_[:,None]; d.line([px(c) for c in E_[int(os.environ.get('SKIP','8')):]],fill=(0,255,90),width=3)
    if os.environ.get('SURV'):      # the county's edge of pavement, red
        import sys as _s; _s.path[:0]=[r'D:\Claude Code\wt\ground\tools\city']; import county_pavement as cp
        if 'G_' not in globals(): globals()['G_']=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg')
        for s_,nm_,g_ in G_.query(x-H,z-H,x+H,z+H):
            if s_!='Edge-of-Pavement': continue
            for h_ in getattr(g_,'geoms',[g_]):
                if h_.geom_type!='Polygon': continue
                for r_ in [h_.exterior,*h_.interiors]: d.line([px(c) for c in r_.coords],fill=(255,40,40),width=2)
    if os.environ.get('GRID'):
        g=float(os.environ['GRID'])
        for v in np.arange(math.ceil((x-H)/g)*g,x+H,g): c=px((v,z)); d.line([c[0],0,c[0],Z],fill=(255,255,255),width=1); d.text((c[0]+2,Z-20),'%d'%v,fill='white',font=fs,stroke_width=2,stroke_fill='black')
        for v in np.arange(math.ceil((z-H)/g)*g,z+H,g): c=px((x,v)); d.line([0,c[1],Z,c[1]],fill=(255,255,255),width=1); d.text((Z-52,c[1]-19),'%d'%v,fill='white',font=fs,stroke_width=2,stroke_fill='black')
    d.rectangle([0,0,170,24],fill='black'); d.text((4,1),'%d,%d'%(x,z),fill='yellow',font=fo); Fm.append(im)
for s in range(0,len(Fm),6):
    W=Image.new('RGB',(3*Z+16,2*Z+8),'white')
    for i,f in enumerate(Fm[s:s+6]): W.paste(f,((i%3)*(Z+8),(i//3)*(Z+8)))
    W.save('%s_%d.jpg'%(O,s//6),quality=88)
print(len(Fm),'frames')
