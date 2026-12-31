# mouthview.py OUT road:station .. : photo along the road (right side down) over the same photo with my lines
import sys,os; A=sys.argv[1:]; os.environ['PX']='16'; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw
O=V.lap7.final()[0]; I=[]; P=float(V.PX)
for q in A[1:]:
    nm,st=q.split(':'); st=float(st); r=O[nm]; a,b=st-34,st+34; s,y,X=V.frame(r,a,b,-15.,9.); ph=Image.fromarray(V.photo(X)); im=ph.copy(); d=ImageDraw.Draw(im)
    for l in r.lines():
        z=np.asarray(l[0],float); i,j=max(int(a),int(max(0,l[1]))),min(int(b),int(l[2]))
        pts=[((k-a)*P,(9.-z[k])*P) for k in range(i,j) if np.isfinite(z[k])]
        for k in range(len(pts)-1):
            if l[4]==1 and (i+k)%6>2 or l[4]==2 and (i+k)%3>0: continue
            d.line((*pts[k],*pts[k+1]),fill=(255,40,40) if l[3]=='w' else (40,120,255),width=2)
    o=Image.new('RGB',(ph.width,2*ph.height+18)); o.paste(ph,(0,16)); o.paste(im,(0,18+ph.height)); ImageDraw.Draw(o).text((2,2),'%s %.0f m, %.0f to %.0f (driving left to right)'%(nm,st,a,b),fill=(255,255,0)); I.append(o)
o=Image.new('RGB',(max(i.width for i in I),sum(i.height+4 for i in I))); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[0],quality=88); print(o.size)
