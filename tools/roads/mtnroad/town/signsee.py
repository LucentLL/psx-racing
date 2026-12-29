# signsee.py <out.jpg> : every lane sign of the trace drawn over its place on the photo, beside the bare photo
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *
import trace_main as T, math
src=open('main/regions_main.py').read(); i=src.index("def sign_("); exec(src[i:src.index("for t0_,v0_,g_ in T.BIKES:")])
o=Image.new('RGB',(len(T.BIKES)*140,560)); P=46.
for k,(t,v,g) in enumerate(T.BIKES):
    im=ystrip(t-3,t+3,v-1.45,v+1.45,P).resize((133,276)); o.paste(im,(k*140,0)); im2=Image.new('RGB',(133,276),(96,98,104)); d=ImageDraw.Draw(im2)
    for q in sign_('shared' if g>0 else 'bike'): q=[(66.5+g*x*P,138-g*(z-(1.4 if g>0 else .8))*P) for x,z in q]; d.line(q,fill=(255,255,255),width=4)
    o.paste(im2,(k*140,282)); ImageDraw.Draw(o).text((k*140+4,4),'%d'%t,fill=(255,0,0))
o.save(AR[1],quality=92)
