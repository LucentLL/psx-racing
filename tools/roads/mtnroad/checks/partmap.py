# partmap.py <file.json> <out.png> <lap m> <half size m> [px per m] : what the file lays, from above, by material, with the town's roofs
import json,sys,numpy as np; from PIL import Image,ImageDraw
d=json.load(open(sys.argv[1])); W=np.load('waypoints.npy')[:,[0,2]]; c=W[int(float(sys.argv[3])/4)]; R=float(sys.argv[4]); k=float(sys.argv[5]) if len(sys.argv)>5 else 6
C={'floor':(150,85,50),'verge':(105,140,70),'median':(105,140,70),'gravel':(170,150,120),'asphalt':(95,95,102),'concrete':(200,200,200),'gutter':(190,185,175),'curb':(225,220,205),'walk':(205,200,190),'ramp':(225,215,200),'white':(255,255,255),'yellow':(250,210,0)}
im=Image.new('RGB',(int(2*R*k),)*2,(40,60,35)); D=ImageDraw.Draw(im); q=lambda P:[(float((x-c[0]+R)*k),float((c[1]+R-z)*k)) for x,z in P]
for m in C:
    for p in d['parts']:
        if p['m']!=m or not len(p['t']): continue
        V=np.array(p['v'],float).reshape(-1,3)[:,[0,2]]; T=V[np.array(p['t'],int).reshape(-1,3)]; T=T[(np.abs(T.mean(1)-c)<R+5).all(1)]
        for t in T: D.polygon(q(t),fill=C[m])
for r in d['roads']: D.line(q(np.array(r['xz']).reshape(-1,2)),fill=(70,70,75),width=int(r['w']*k))
for b in json.load(open('main/brock_town.json'))['buildings']: P=np.array(b['xz']).reshape(-1,2); D.polygon(q(P),fill=(90,40,40),outline=(255,220,120))
im.save(sys.argv[2])
