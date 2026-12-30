# endpic.py TILES PREFIX [NAME:start|end ..] : every end of the lap's profiles in the finished tiles: photo above, tile below, 60 m of the neighbor street and 40 m of ours, the border as a pink line; and in numbers how far every line and both pavement edges jump there
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; os.environ['PX']='10'; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont
O=V.lap7.final()[0]; g=V.tiles(); F=ImageFont.truetype('arial.ttf',14); H=15.; P=V.PX; I=[]
ALL=[(n,e) for n in O for e in('start','end')]; W=[tuple(q.rsplit(':',1)) for q in A[2:]] or ALL
def scan(G,y,k):   # one column (median of three) -> pavement span round the lines, yellow and white lines
    c=G[:,k].astype(int); w=(c>240).all(1); ye=(c[:,0]>240)&(c[:,2]<60); pv=(np.abs(c-[66,66,70]).sum(1)<8)|w|ye
    def runs(m): i=np.flatnonzero(np.diff(np.r_[0,m.astype(int),0])); return [(float(y[a]),float(y[b-1])) for a,b in zip(i[::2],i[1::2])]
    r=[q for q in runs(pv) if q[0]-q[1]>2.]; return r,[round((a+b)/2,2) for a,b in runs(w)],[round((a+b)/2,2) for a,b in runs(ye)]
for nm,e in W:
    r=O[nm]; s0=-60. if e=='start' else r.L-40.; b=0. if e=='start' else r.L
    s,y,X=V.frame(r,s0,s0+100,-H,H); ph=Image.fromarray(V.photo(X)); T=V.game(X,s,g); im=Image.fromarray(T); o=Image.new('RGB',(ph.width+30,2*ph.height+24)); o.paste(ph,(30,20)); o.paste(im,(30,ph.height+22)); d=ImageDraw.Draw(o)
    d.text((2,2),'%s %s | piece %d | photo above, finished tile below | pink = where the new plan begins or ends'%(nm,e,r.ch[0 if e=='start' else -1][0]),fill=(255,255,0),font=F); x=30+(b-s0)*P; d.line((x,20,x,o.height),fill=(255,0,255))
    for t in range(-12,13,4): yy=(H-t)*P; [d.text((3,yy+q-7),str(t),fill=(255,255,0),font=F) for q in(20,ph.height+22)]
    k=lambda v:int(np.clip((b+v-s0)*P,0,T.shape[1]-1)); f='D:/Claude Code/scratch_1224/lanes/v/%s%02d.jpg'%(A[1],len(I)); o.save(f,quality=90); I.append(f); print('##',f[-12:],nm,e,'node',[round(float(v),1) for v in (r.B.M[0] if e=='start' else r.B.M[-1])])
    for v in(-12,-8,-4,-1.5,1.5,4,8,12): print('   %+5.1f m pavement %s white %s yellow %s'%((v,)+(lambda q:([(round(a,1),round(b_,1)) for a,b_ in q[0]],q[1],q[2]))(scan(T,y,k(v)))))
