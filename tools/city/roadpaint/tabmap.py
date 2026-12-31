# tabmap.py TABLE.tsv OUT.jpg PX x z HALF [..] : photo | the same with the profile table on it: left edge light blue, yellow line yellow (only where the table says "not open"), right edge red; the station every 10 m
import sys,csv,collections; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont
T=collections.defaultdict(list); [T[q['road']].append(q) for q in csv.DictReader(open(A[0]),delimiter='\t')]; PX=float(A[2]); F=ImageFont.truetype('arial.ttf',11); G=ImageFont.truetype('arialbd.ttf',14); I=[]; fl=lambda v:float(v) if v else float('nan')
for k in range(3,len(A)-2,3):
    x,z,h=map(float,A[k:k+3]); n=int(2*h*PX); Y=np.stack(np.meshgrid(x-h+(np.arange(n)+.5)/PX,z+h-(np.arange(n)+.5)/PX),-1); a=Image.fromarray(V.photo(Y)); b=a.copy(); d=ImageDraw.Draw(b); w=lambda p:((p[0]-x+h)*PX,(z+h-p[1])*PX); near=set()
    for nm,v in T.items():
        for q0,q1 in zip(v,v[1:]):
            for ke,col in(('left_edge',(90,220,255)),('yellow',(255,235,0)),('right_edge',(255,50,50))):
                if ke=='yellow' and '1' in(q0['open_at_the_median'],q1['open_at_the_median']): continue
                p,r=[(fl(q[ke+'_x']),fl(q[ke+'_z'])) for q in(q0,q1)]
                if p[0]!=p[0] or r[0]!=r[0] or abs(p[0]-x)>h or abs(p[1]-z)>h or np.hypot(p[0]-r[0],p[1]-r[1])>6: continue
                near.add(nm); d.line([w(p),w(r)],fill=col,width=2 if ke=='yellow' else 1)
                if ke=='left_edge' and int(q0['station_m'])%10==0: d.text(w(p),q0['station_m'],font=F,fill=(255,255,255))
    d.text((6,4),'%.0f, %.0f  '%(x,z)+', '.join(sorted(near)),font=G,fill=(255,255,0)); o=Image.new('RGB',(2*n+6,n)); o.paste(a,(0,0)); o.paste(b,(n+6,0)); I.append(o)
o=Image.new('RGB',(max(i.width for i in I),sum(i.height+4 for i in I))); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[1],quality=91); print(o.size)
