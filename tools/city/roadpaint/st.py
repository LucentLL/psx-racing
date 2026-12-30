# st.py OUT "ROAD,from,to,ylo,yhi" ... : the photo along the road, straightened, with the road's own metres: line every metre at the left border, y at both sides, station on top (env PX)
import sys; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; lap7=V.lap7; from PIL import Image,ImageDraw
O,c=(lap7.final()[:2] if __import__("os").environ.get("FIN") else lap7.roads(False)); I=[]
for q in A[1:]:
    nm,a,b,y0,y1=q.split(','); a,b,y0,y1=map(float,(a,b,y0,y1)); r=O[nm]; s,y,X=V.frame(r,a,b,y0,y1); im=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(im); P=V.PX
    for v in range(int(np.ceil(y0)),int(y1)+1):
        u=(y[0]-v)*P
        for w in(0,1): x=0 if w==0 else im.width-14; d.line([(x,u),(x+14,u)],fill=(255,0,0) if v%5 else (0,255,0))
        d.text((16,u-6),str(v),fill=(255,255,0),font=V.F)
    for v in range(int(np.ceil(a/10))*10,int(b),10): d.line([((v-s[0])*P,0),((v-s[0])*P,8)],fill=(255,0,0)); d.text(((v-s[0])*P+2,8),str(v),fill=(255,255,0),font=V.F)
    for y_ in(r.r0,): pts=[((j-s[0])*P,(y[0]-y_[j])*P) for j in range(int(max(0,a)),int(min(b,len(r.g)-1)))]; [d.point(z,fill=(0,255,255)) for z in pts[::2]]
    if len(A)>1 and __import__('os').environ.get('DRAW'):
        for y_,la,lb,col,ds in r.lines():
            for j in range(int(max(la,a)),int(min(lb,b))-1):
                if ds==1 and j%12>2 or ds==2 and j%3: continue
                if np.isfinite(y_[j]) and np.isfinite(y_[j+1]): d.line([((j-s[0])*P,(y[0]-y_[j])*P),((j+1-s[0])*P,(y[0]-y_[j+1])*P)],fill=(255,0,255) if col=='w' else (255,160,0),width=2)
        for n2,r2 in O.items():   # the other roadways' lines, thin
            if n2==nm or __import__('os').environ.get('FIN') is None: continue
            for y_,la,lb,col,ds in r2.lines():
                M=r2.xy(y_)[la:lb]; M=M[np.isfinite(M).all(1)]; ok=(np.abs(M-r.B.M[int(max(0,min(a+(b-a)/2,len(r.g)-1)))]).max(1)<(b-a)/2+20) if len(M) else []; M=M[ok] if len(M) else M; z=[r.sy(p) for p in M]
                for (u,v),(u2,v2) in zip(z,z[1:]):
                    if abs(u-u2)<4: d.line([((u-s[0])*P,(y[0]-v)*P),((u2-s[0])*P,(y[0]-v2)*P)],fill=(120,255,120) if col=='w' else (255,255,0),width=1)
        for yy in(r.EL,r.ER):
            for j in range(int(a),int(min(b,len(r.g)-1))-1): 
                if np.isfinite(yy[j]): d.point(((j-s[0])*P,(y[0]-yy[j])*P),fill=(0,255,255))
        for e,bars in r.chevrons():
            for p,q_ in bars: z=[r.sy(p),r.sy(q_)]; d.line([((u-s[0])*P,(y[0]-v)*P) for u,v in z],fill=(255,0,255),width=2)
    if __import__('os').environ.get('TOD'):
        import isl; ids=set()
        M=r.B.M[int(max(0,a)):int(b)]; lo_,hi_=M.min(0)-20,M.max(0)+20
        import lapgen; f=lapgen.near_lanes([r.ch[-3:],r.ch[:3]],c)
        for ty,k,_,Pw in isl.ways(f):
            if ty!='L': continue
            Pw=np.array(Pw,float)[:,:2]; Pw=Pw[((Pw>lo_)&(Pw<hi_)).all(1)]; z=[r.sy(p) for p in Pw[::4]]; z=[((u-s[0])*P,(y[0]-v)*P) for u,v in z if a<u<b]
            if len(z)>1: d.line(z,fill=(0,255,255),width=2)
    d.text((60,im.height-14),q,fill=(0,255,0),font=V.F); I.append(im)
W=max(i.width for i in I); o=Image.new('RGB',(W,sum(i.height+4 for i in I))); h=0
for i in I: o.paste(i,(0,h)); h+=i.height+4
o.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[0],quality=90); print(o.size)
