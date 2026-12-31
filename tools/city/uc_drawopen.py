# uc/drawopen.py LIST.tsv x,z HALF OUT.jpg [LOTPLAN] : the openings, corners and ways of the list (and the last lots of a plan) on the photo
import sys,os,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import ph; from PIL import Image,ImageDraw
x,z=map(float,sys.argv[2].split(',')); H=float(sys.argv[3]); Z=1400; im,_=ph.crop(*city_to_photo(x,z),H,Z); im=im.convert('RGB'); d=ImageDraw.Draw(im); T=lambda p:((p[0]-x+H)*Z/2/H,(z+H-p[1])*Z/2/H); CO={'3':(80,255,80),'4':(255,220,0),'5':(80,200,255)}
if len(sys.argv)>5:
    src=open(r'D:\Claude Code\wt\ground\tools\city\lot_tidy.py',encoding='utf-8').read().replace('raise SystemExit("read %d of %d bytes" % (p, len(d)))','pass'); m=type(sys)('lt'); exec(compile(src,'lt','exec'),m.__dict__)
    for p in m.read(sys.argv[5])[1][-12:]:
        for q in p[1]: d.line([T(v) for v in list(q)+[q[0]]],fill=(255,60,255),width=4)
for l in open(sys.argv[1]).read().split('\n')[1:]:
    c=l.split('\t')
    if len(c)>9: q=np.array(list(map(float,c[2:10]))).reshape(4,2); d.line([T(v) for v in list(q)+[q[0]]],fill=CO[c[1]],width=2)
im.save(sys.argv[4],quality=88)
