# the owner's two files: 1. driver's views, 2. photo | read | built; feet and miles, large enough for a phone
import sys; sys.path.insert(0,'.')
import gatesheet as g
from gatesheet import *
import textwrap
W=1440; F=lambda n,b=0: ImageFont.truetype('arialbd.ttf' if b else 'arial.ttf',n)
def lines(t,f,w):
    o=[];c=''
    for x in t.split(' '):
        if f.getlength((c+' '+x).strip())>w: o.append(c); c=x
        else: c=(c+' '+x).strip()
    return o+[c]
def page(out,title,intro,blocks,still):
    B=[]                                                    # (kind, thing, height)
    def tx(t,f,c,gap=8,ind=0):
        for l in lines(t,f,W-40-ind): B.append(('t',(l,f,c,ind),f.size+gap))
    tx(title,F(60,1),(255,255,255)); B.append(('s',0,10))
    for t in intro: tx(t,F(44),(220,220,220))
    B.append(('s',0,14))
    for k,t,im in blocks:
        tx(t,F(48,1),k); B.append(('i',im,im.height+14))
    B.append(('s',0,10)); tx('Still different:',F(54,1),(255,140,120))
    for t in still: tx('-  '+t,F(44),(238,238,238))
    H=sum(b[2] for b in B)+40; o=Image.new('RGB',(W,H),(16,16,16)); d=ImageDraw.Draw(o); y=16
    for k,x,h in B:
        if k=='t': d.text((20+x[3],y),x[0],fill=x[2],font=x[1])
        elif k=='i': o.paste(x,((W-x.width)//2,y))
        y+=h
    o.save(out,quality=88); print(out,o.size)
def fit(p): i=Image.open(p).convert('RGB'); return i.resize((W,round(W*i.height/i.width)),Image.LANCZOS)
AM,GR,WH=(255,210,90),(140,230,140),(255,255,255)
def run(still,intro1,intro2,spots,out1,out2,extra=()):
    bl=[]
    for f,n in spots: bl+=[(AM,n+' - TODAY',fit(OLD+f)),(GR,n+' - NEW, same spot, same light',fit(NEW+f))]
    for f,n in extra: bl.append((GR,n,fit(NEW+f)))
    page(out1,'Valley Boulevard, Blowing Rock: the driver\'s view',intro1,bl,still)
    V0,V1=-32,22; ppm=W/240.; e=[7746+240*i for i in range(8)]; bl=[]
    for a,b in zip(e[:-1],e[1:]):
        q=lambda s:(lapm(s)-lapm(7746.6))/1609.344
        ph=flat(supers(lambda *q: ST.strip(S,*q,12),a,b,V0,V1,ppm)); rd=flat(supers(read,a,b,V0,V1,ppm)); gm=flat(supers(lambda *q: game(TN,*q),a,b,V0,V1,ppm)); h=ph.height+rd.height+gm.height+12
        o=Image.new('RGB',(W,h),(16,16,16)); y=0
        for im in (ph,rd,gm): o.paste(im.resize((W,im.height)),(0,y)); y+=im.height+6
        bl.append((WH,'%.2f to %.2f mi'%(max(0,q(a)),q(b)),o))
    page(out2,'Valley Boulevard, Blowing Rock: from above',intro2,bl,still)
