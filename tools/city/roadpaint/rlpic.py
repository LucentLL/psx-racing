# rlpic.py DUMPDIR WAYS x z half out names.. : rivals' roads over curbs, strips, islands and the traffic's lanes, from above
import sys,struct,glob,numpy as np; from PIL import Image,ImageDraw
D,W,x,z,h,out=sys.argv[1:7]; x,z,h=float(x),float(z),float(h); N=sys.argv[7:]; K="D:/Claude Code/scratch_1224/batch1/root30/"; sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city/roadpaint'); import plan_curbs as PC
S=1300; q=S/(2*h); T=lambda P:[(float((p[0]-x+h)*q),float((h-(p[1]-z))*q)) for p in P]; im=Image.new('RGB',(S,S),(60,60,60)); d=ImageDraw.Draw(im)
f=K+'Assets/PSXRacing/Resources/charlotte_paintplan.bytes'; Z,end,_=PC.paint(f); r=PC.R(open(f,'rb').read()); r.p=end
for i in range(r.u('i')):
    P=[r.u('ff') for _ in range(r.u('i'))]
    if any(abs(p[0]-x)<h+40 and abs(p[1]-z)<h+40 for p in P): d.line(T(P),fill=(230,230,230),width=3)
for l in open(W):
    if not l.strip() or l[0] in '#': continue
    w=l.split()
    try: 
        v=[c for c in w if ',' in c]; P=[tuple(map(float,c.split(','))) for c in v]
    except ValueError: continue
    if P and any(abs(p[0]-x)<h and abs(p[1]-z)<h for p in P): d.line(T(P),fill=(80,140,255),width=2)
C=[(255,80,60),(255,200,0),(60,255,90),(255,90,255)]
for i,n in enumerate(N):
    L=[l.rstrip('\n').split(',') for l in open(f'{D}/{n}.csv') if l[0]!='#']; P=[(float(l[0]),float(l[2])) for l in L]; d.line(T(P),fill=C[i%4],width=3)
    for k,p in enumerate(P):
        if abs(p[0]-x)<h and abs(p[1]-z)<h: a=T([p])[0]; d.ellipse((a[0]-4,a[1]-4,a[0]+4,a[1]+4),fill=C[i%4]); (k%3==0) and d.text((a[0]+6,a[1]),str(k),fill=C[i%4])
im.save(out)
