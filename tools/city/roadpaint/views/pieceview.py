# pieceview.py OUT PX YHALF ROW_M ids[,ids..] [ids..] : the photo along any chain of pieces in the frame of its own road (same frame as eyeroads.py), stations and metres to the left, to read lines from; pieces of the NEW street file
import sys,os,json; A=sys.argv[1:]; os.environ['PX']=A[1]; os.environ['ENDS']='0'; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np,streetnum as S,roadline as RL,profile as PF,eyeroads,street as St; from PIL import Image,ImageDraw,ImageFont
CT=St.City(V.lap7.CITY); c=CT; RD=type('R',(),{'piece':lambda s,i:([(0,1,0)],[None])})(); P=[np.array(p,float)[:,:2] for p in CT.P]; F=ImageFont.truetype('arial.ttf',14); H=float(A[2]); RW=float(A[3]); I=[]
for q in A[4:]:
    ids=[int(i) for i in q.split(',')]; json.dump({'v':dict(ids=ids,J=[],slots=[['T',0,0,0,9999,9999,'R']],line=[[0,0],[3,0],[6,0],[9999,0]])},open('tmp/_pv.json','w')); r=list(eyeroads.build(c,P,RD,table='tmp/_pv.json')[0].values())[0]; a=0.
    while a<r.L-2:
        b=min(a+RW,float(r.L)); s,y,X=V.frame(r,a,b,-H,H); ph=Image.fromarray(V.photo(X)); o=Image.new('RGB',(int(RW*V.PX)+34,ph.height+20)); o.paste(ph,(34,18)); d=ImageDraw.Draw(o)
        for g in range(int(np.ceil(a/5))*5,int(b)+1,5): x=34+(g-a)*V.PX; d.line((x,12,x,18),fill=(255,255,0)); d.text((x+2,1),str(g),fill=(255,255,0),font=F)
        for t in range(int(-H)+1,int(H),2): yy=18+(H-t)*V.PX; d.text((3,yy-8),str(t),fill=(255,255,0),font=F); d.line((26,yy,34,yy),fill=(255,255,0)); [d.point((34+(g-a)*V.PX,yy),fill=(255,0,255)) for g in np.arange(a,b,1.)]
        d.text((40,20),q,fill=(255,120,255),font=F); I.append(o); a=b
h=sum(i.height+4 for i in I); o=Image.new('RGB',(max(i.width for i in I),h)); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[0],quality=90); print(o.size)
