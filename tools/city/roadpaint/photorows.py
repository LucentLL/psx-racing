# photorows.py CHAINFIRST FROM TO OUTPREFIX [STRIPS.json] [HIGH 17] : the photo along a chain, 100 m per row at 16 px per metre, three rows per picture, to read paint from (with STRIPS: my lines laid over it, photo and lines in one, the line one pixel wide so that the paint shows on both sides)
# a pixel (x,y) of row k: station = its first metre + x/16, metres left of the chain = HIGH - (y - top of the row)/16; a tick line every 5 m to the left
import sys,json,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,street as St,numpy as np,roadline as RL,frames as FR; from scipy.spatial import cKDTree; from PIL import Image,ImageDraw,ImageFont
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); Q,K=FR.line(c,CH,P,A[0]); PX=float(os.environ.get('RPX','16')); V.PX=PX; HI=float(A[5]) if len(A)>5 else 17.; F=ImageFont.truetype('arialbd.ttf',13)
gg=np.arange(K[0],K[-1]+1e-6,1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,K[0],K[-1]))-RL.at(Q,K,np.clip(gg-15,K[0],K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]; tr=cKDTree(MM); f=lambda s,Z:np.c_[np.interp(s,gg,Z[:,0]),np.interp(s,gg,Z[:,1])]
ST=json.load(open(A[4])) if len(A)>4 and A[4]!='-' else None; rows=[]
def sy(p): p=np.atleast_2d(np.array(p,float)); k=tr.query(p)[1]; d=p-MM[k]; return np.c_[gg[k]+(d*TT[k]).sum(1),(d*NN[k]).sum(1)]
if ST: SYS=[(o,sy(o['pts'])) for o in ST]
def dash(p,on,off):
    p=np.array(p,float); k=RL.cum(p); o=[]; t=0.
    while t<k[-1]-.3: u=np.r_[t,k[(k>t)&(k<t+on)],min(k[-1],t+on)]; o.append(RL.at(p,k,u)); t+=on+off
    return o
AR={'left':[(0,-1.6),(0,.2),(.9,1.3)],'right':[(0,-1.6),(0,.2),(-.9,1.3)],'through':[(0,-1.8),(0,1.2)],'word':[(-1,0),(1,0)],'u-turn':[(0,-1.6),(0,1.0),(1.1,1.0),(1.1,-.2)]}
def lift(C):   # what lies in the shadow of a building or tree comes out as bright as the rest
    from scipy.ndimage import median_filter,gaussian_filter,zoom
    L=C.mean(-1); s=L[::8,::8]; m=gaussian_filter(median_filter(s,9),1.); m=zoom(m,(L.shape[0]/m.shape[0],L.shape[1]/m.shape[1]),order=1)[:L.shape[0],:L.shape[1]]; k=np.clip(100/np.maximum(m,8),.8,4.5)[...,None]; return np.clip((C*k-100)*np.where(k>1.6,1.25,1.)+100,0,255).astype(np.uint8)
g=float(A[1]); H=int(2*HI*PX)
while g<min(float(A[2]),K[-1])-3:
    st=g+(np.arange(1600)+.5)/PX; y=HI-(np.arange(H)+.5)/PX; X=f(np.clip(st,K[0],K[-1]),MM)[None]+f(np.clip(st,K[0],K[-1]),NN)[None]*y[:,None,None]; ph=Image.fromarray(lift(np.asarray(V.photo(X)).astype(float))); im=[ph]
    if ST:
        ov=ph.copy(); d=ImageDraw.Draw(ov); pt=lambda q:[((a-g)*PX,(HI-b)*PX) for a,b in q]
        for o,q in SYS:
            if q[:,0].max()<g or q[:,0].min()>g+1600/PX: continue
            if o['kind'] in('arrow','word'):
                w0=np.array(o['pts'][0]); t=np.array(o['dir']); nn=np.array([-t[1],t[0]]); [d.line(pt(sy([w0+t*b+nn*a for a,b in AR.get(z,AR['through'])])),fill=(255,0,255),width=4) for z in (o['style'].split() if o['kind']=='arrow' else ['word'])]; continue
            col=(255,0,255) if o['col']=='y' else (60,120,255) if o['kind']=='stop bar' else {'broken':(0,255,255),'dots':(150,255,0)}.get(o['style'],(255,40,40))
            for s in(o['dashes'] if 'dashes' in o else {'broken':lambda:dash(o['pts'],3.05,9.14),'dots':lambda:dash(o['pts'],.91,2.74)}.get(o['style'],lambda:[o['pts']])()): [d.line([(x,y_+k) for x,y_ in pt(sy(s))],fill=col,width=1) for k in((0,) if o['style']!='double' else (-2,2))]
        im=[ov]
    for j,m in enumerate(im):
        o=Image.new('RGB',(1600,H+20)); o.paste(m,(0,18)); d=ImageDraw.Draw(o)
        for t in range(int(np.ceil(g/10))*10,int(g+1600/PX)+1,10 if PX<20 else 5): d.line(((t-g)*PX,13,(t-g)*PX,18),fill=(255,255,0)); d.text(((t-g)*PX+3,1),str(t),fill=(255,255,0),font=F)
        for b in range(-15,16,5): Y=18+(HI-b)*PX; d.line((0,Y,10,Y),fill=(255,255,0)); d.text((12,Y-7),str(b),fill=(255,255,0),font=F)
        rows.append(o)
    g+=1600/PX
n=3
for k in range(0,len(rows),n):
    q=rows[k:k+n]; O=Image.new('RGB',(1600,sum(r.height for r in q))); y_=0
    for r in q: O.paste(r,(0,y_)); y_+=r.height
    O.save('%s_%05d.jpg'%(A[3],int(float(A[1])+1600/PX*k)),quality=86)
print('done',len(rows),[round(float(v)) for v in (K[-1],)])
