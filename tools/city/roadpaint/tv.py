# tv.py TILES OUT M x,z [x,z ..] : the paint of finished tiles (triangles, white and yellow) from above, next to the photo of the same place, M metres wide
import sys; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']; import mos,numpy as np,os,re; from PIL import Image,ImageDraw
s=open('tilecheck.py',encoding='utf-8').read(); ns={'__name__':'tc','sys':sys,'os':os}; import glob; ns['glob']=glob
exec(s[:s.index('\ndef tiles')].replace('sys.argv','_AV') if False else s[s.index('import numpy as np') and 0:s.index('\ndef tiles')],ns) if False else None
sys.argv=['x',A[0],'lap7','tmp/none.tsv']; exec(compile(s[:s.index('\nclass Paint')],'tc','exec'),ns); G2=ns['G2']; M=float(A[2]); N=700; W=[]
C={}
def tri(k):
    if k in C: return C[k]
    f='%s/t%d_%d.bin'%(A[0],*k); P={0:[],1:[]}
    if os.path.exists(f):
        raw,sl=G2['parse'](f)
        for m,g,t,u in raw:
            z=int(sl[1][g]) if m==1 else -1
            if z not in G2['COL'] or u is None: continue
            for c,y in G2['COL'][z]: P[y%10].append(t[(np.abs(u-c)<.0085).all(1)][:,:,[0,2]])
    C[k]={c:np.concatenate(v) if v else np.zeros((0,3,2)) for c,v in P.items()}; return C[k]
for q in A[3:]:
    x,z=map(float,q.split(',')); im,cov=mos.pmos(x,z,M,N); im=im.convert('RGB'); o=Image.new('RGB',(2*im.width+4,im.height)); o.paste(im,(im.width+4,0)); g=Image.new('RGB',im.size,(70,70,74)); d=ImageDraw.Draw(g); k=im.width/M
    for i in range(int((x-M)//256)-1,int((x+M)//256)+2):
        for j in range(int((z-M)//256)-1,int((z+M)//256)+2):
            for c,v in tri((i,j)).items():
                v=v[(np.abs(v-np.array((x,z))).max(2)<M*.75).any(1)] if len(v) else v
                for t in v: d.polygon([((a-x)*k+im.width/2,im.height/2-(b-z)*k) for a,b in t],fill=(240,240,240) if c==0 else (250,200,0))
    d.text((5,5),q,fill=(255,255,255)); o.paste(g,(0,0)); W.append(o)
o=Image.new('RGB',(W[0].width,sum(i.height+4 for i in W))); h=0
for i in W: o.paste(i,(0,h)); h+=i.height+4
o.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[1],quality=92); print(o.size)
