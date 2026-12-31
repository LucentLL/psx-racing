# uc/edgephoto.py x,z HALF OUT.jpg "file.npz|ROAD|r,g,b" .. ["curbs|ROAD|r,g,b"] : edge lines on the photo, a dot every 2 m, stations every 10 m
import sys,os,csv,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import ph; from PIL import Image,ImageDraw
x,z=map(float,sys.argv[1].split(',')); H=float(sys.argv[2]); Z=1400; im,_=ph.crop(*city_to_photo(x,z),H,Z); im=im.convert('RGB'); d=ImageDraw.Draw(im); T=lambda p:((p[0]-x+H)*Z/2/H,(z+H-p[1])*Z/2/H)
for a in sys.argv[4:]:
    f,g,c=a.split('|'); c=tuple(map(int,c.split(',')))
    if f.endswith('.npz'): E=np.load(f,allow_pickle=True); q,s=E[g+'|xy'],E[g+'|s']
    elif 'curbs_c7' in f: R=[r for r in csv.DictReader(open(f),delimiter='\t') if r['side_of_travel']==g and r['x'] and abs(float(r['x'])-x)<H and abs(float(r['z'])-z)<H]; q=np.array([[float(r['x']),float(r['z'])] for r in R]); s=np.array([float(r['chain_m']) for r in R]); print([(r['chain'],r['piece'],r['chain_m'],r['edge'],r['what'],r['source'],r['x'],r['z']) for r in R][::3])
    else:
        R=[r for r in csv.DictReader(open(f),delimiter='\t') if r['road']==g]; kx=[k for k in R[0] if k.endswith('_x')]; col=os.environ.get('COL',kx[-1][:-2]); R=[r for r in R if r[col+'_x']]; q=np.array([[float(r[col+'_x']),float(r[col+'_z'])] for r in R]); s=np.array([float(r['station_m']) for r in R])
    for p,t in zip(q,s):
        u,v=T(p)
        if 0<u<Z and 0<v<Z:
            d.ellipse([u-3,v-3,u+3,v+3],fill=c)
            if int(t)%10==0: d.text((u+8,v-6),'%d'%t,fill=c)
im.save(sys.argv[3],quality=88)
