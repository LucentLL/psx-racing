# paintsheet.py STRIPS.json SURVEY.pkl OUT.jpg CHAINFIRST FROM TO [PXM 4] [LOW -16] [HIGH 38] : photo | the surveyed pavement with the paint strips on it, along a street
import sys,json,pickle,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.','C:/Users/mcgee/PSXWork/pc152/trace']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,street as St,numpy as np,roadline as RL,frames as FR,survey as SV; from PIL import Image,ImageDraw,ImageFont
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); Q,K=FR.line(c,CH,P,A[3]); g,g2=float(A[4]),min(float(A[5]),K[-1])
PX=float(A[6]) if len(A)>6 else 4.; LO=float(A[7]) if len(A)>7 else -16.; HI=float(A[8]) if len(A)>8 else 38.; V.PX=PX; ROW=1600./PX; F=ImageFont.truetype('arialbd.ttf',13); ST=json.load(open(A[0])); Z=pickle.load(open(A[1],'rb')); D='C:/Users/mcgee/PSXWork/dd/county_impervious_2026-12-20/'
AR={'left':[(0,-1.6),(0,.2),(.9,1.3)],'right':[(0,-1.6),(0,.2),(-.9,1.3)],'through':[(0,-1.8),(0,1.2)],'u-turn':[(0,-1.6),(0,1.0),(1.1,1.0),(1.1,-.2)]}
def dash(p,on,off):
    p=np.array(p,float); k=RL.cum(p); o=[]; t=0.
    while t<k[-1]-.3:
        u=np.r_[t,k[(k>t)&(k<t+on)],min(k[-1],t+on)]; o.append(RL.at(p,k,u)); t+=on+off
    return o
def draw(X):
    x0,z0=X.reshape(-1,2).min(0)-6; x1,z1=X.reshape(-1,2).max(0)+6; k=12. if PX<=6 else 3*PX; W=int((x1-x0)*k); H=int((z1-z0)*k); I=Image.new('RGB',(W,H),(96,128,74)); d=ImageDraw.Draw(I); T=lambda q:[((x-x0)*k,(z1-z)*k) for x,z in q]
    from shapely.geometry import box,Point as SPt,Polygon as SPg; bb=box(x0,z0,x1,z1)
    def fill(gs,col,edge=None,w=1):
        for g_ in gs:
            for poly in getattr(g_,'geoms',[g_]):
                if poly.geom_type!='Polygon' or not poly.intersects(bb): continue
                M=Image.new('1',(W,H),0); m=ImageDraw.Draw(M); m.polygon(T(poly.exterior.coords),fill=1); [m.polygon(T(r.coords),fill=0) for r in poly.interiors]; I.paste(col,(0,0),M)
                if edge: [d.line(T(r.coords),fill=edge,width=w) for r in [poly.exterior]+list(poly.interiors)]
    lots=SV.load(D+'commercial/unzipped/Impervious_Commercial.gpkg','Impervious_Commercial',x0,z0,x1,z1,('subtheme',)); sf=SV.load(D+'residential/unzipped/Impervious_Singlefamily.gpkg','Impervious_Singlefamily',x0,z0,x1,z1,('subtheme',))
    fill([q for q,s in lots if s=='Paved'],(98,98,100)); fill([q for q,s in sf if s=='Driveway'],(150,150,146)); fill(Z['side'],(178,176,168)); fill([Z['U'].buffer(.06).buffer(-.06).intersection(bb.buffer(5))],(66,66,70),(205,205,198),4)
    for v in Z.get('drv',[]):   # driveway openings: the slab from the curb line out over the walk
        a_,b_=np.array(v['p0'],float),np.array(v['p1'],float); e_=(b_-a_)/max(1e-6,np.hypot(*(b_-a_))); n_=np.array([-e_[1],e_[0]]); m_=(a_+b_)/2; n_=-n_ if Z['U'].contains(SPt(m_+n_*1.5)) else n_; con=v.get('kind','concrete apron')=='concrete apron'
        fill([SPg([a_-n_*.25,b_-n_*.25,b_+n_*3.4-e_*0,a_+n_*3.4])],(196,193,184) if con else (66,66,70)); [d.line(T(np.array([q_-n_*.1,q_+n_*3.4])),fill=(140,138,130) if con else (205,205,198),width=2) for q_ in(a_,b_)]; con and d.line(T(np.array([a_,b_])),fill=(140,138,130),width=2)
    for kd,p in Z['med']: fill([p],(96,128,74) if kd=='grass' else (176,172,160),(205,205,198),4)
    fill(Z.get('planted',[]),(96,128,74))
    fill([q for q,s in lots+sf if s=='Building'],(140,96,78))
    for w_ in XW:   # crosswalks: two lines and rungs
        a_,b_=np.array(w_['p0']),np.array(w_['p1']); v_=(b_-a_)/np.hypot(*(b_-a_)); v_=np.array([-v_[1],v_[0]])*w_['width']/2; r=np.array([a_+v_,b_+v_,b_-v_,a_-v_])
        if r[:,0].max()<x0 or r[:,0].min()>x1 or r[:,1].max()<z0 or r[:,1].min()>z1: continue
        L_=np.hypot(*(r[1]-r[0])); [d.line(T(np.array(e)),fill=(255,255,255),width=max(1,int(.15*k))) for e in((r[0],r[1]),(r[3],r[2]))]
        for t_ in np.arange(.6,L_-.2,1.2): d.line(T(np.array([r[0]+(r[1]-r[0])*t_/L_,r[3]+(r[2]-r[3])*t_/L_])),fill=(255,255,255),width=max(1,int(.35*k)))
    for o in ST:
        q=np.array(o['pts']); 
        if q[:,0].max()<x0 or q[:,0].min()>x1 or q[:,1].max()<z0 or q[:,1].min()>z1: continue
        col=(255,255,255) if o['col']=='w' else (255,190,0); w=max(1,int(round(max(o['width'],1.05/PX)*k)))
        if o['kind'] in('arrow',):
            for sty in o['style'].split():
                t=np.array(o['dir']); n=np.array([-t[1],t[0]]); L=[tuple(q[0]+t*b+n*a) for a,b in AR[sty]]; d.line(T(L),fill=col,width=int(.35*k)); e=np.array(L[-1]); u=e-np.array(L[-2]); u/=np.hypot(*u); v=np.array([-u[1],u[0]]); d.polygon(T([e+u*.9,e+v*.75-u*.1,e-v*.75-u*.1]),fill=col)
        elif o['kind']=='word' and o['style']=='BIKE':   # the bike symbol: two wheels, frame, rider
            t=np.array(o['dir']); n=np.array([-t[1],t[0]]); g_=lambda L:T([tuple(q[0]+t*b*1.0-n*a*.55) for a,b in L]); w_=max(1,int(.1*k)); c_=lambda x,y,r_:[(x+r_*np.cos(e),y+r_*np.sin(e)*.55) for e in np.linspace(0,6.3,14)]
            [d.line(g_(L),fill=col,width=w_) for L in(c_(-.62,-.6,.36),c_(.62,-.6,.36),[(-.62,-.6),(-.2,-.05),(.45,-.05),(0,-.6),(-.62,-.6)],[(.62,-.6),(.45,.1)],[(0,-.6),(-.25,.1),(.1,.6),(.45,.15)],c_(.2,.85,.14))]
        elif o['kind']=='word':
            t=np.array(o['dir']); n=np.array([-t[1],t[0]]); w1,h1=(.42,2.4) if o['style']=='ONLY' else (.46,2.4) if o['style']=='BUS' else (.75,3.2); gp=.24 if o['style'] in('ONLY','BUS') else .16; LT={'B':'0,0 0,1 .8,1 1,.75 .8,.5 0,.5 .8,.5 1,.25 .8,0 0,0','U':'0,1 0,0 1,0 1,1','O':'0,0 0,1 1,1 1,0 0,0','N':'0,0 0,1 1,0 1,1','L':'0,1 0,0 1,0','Y':'.5,0 .5,.5 0,1 .5,.5 1,1','S':'0,0 1,0 1,.5 0,.5 0,1 1,1','C':'1,0 0,0 0,1 1,1','H':'0,0 0,1 0,.5 1,.5 1,1 1,0'}; W_=o['style']
            for i_,ch in enumerate(LT[c_] for c_ in W_):
                L=np.array([[float(v) for v in e.split(',')] for e in ch.split()]); a=(i_-(len(W_)-1)/2)*(w1+gp)+(L[:,0]-.5)*w1; b=(L[:,1]-.5)*h1; d.line(T(q[0]+t*b[:,None]-n*a[:,None]),fill=col,width=max(1,int(.13*k)))
        else:
            if o['style']=='double' and len(q)>1:
                e_=np.gradient(q,axis=0); e_/=np.hypot(*e_.T)[:,None]+1e-9; e_=np.c_[-e_[:,1],e_[:,0]]*max(.1,.8/PX); [d.line(T(q+e_*u_),fill=col,width=w) for u_ in(-1,1)]; continue
            for s in([np.array(e_,float) for e_ in o['dashes']] if 'dashes' in o else {'broken':lambda:dash(q,3.05,9.14),'dots':lambda:dash(q,.91,2.74)}.get(o['style'],lambda:[q])()): d.line(T(s),fill=col,width=w)
    return np.array(I),x0,z1,k
XW=json.load(open(os.environ.get('MEDF','C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle')+'/crossings.json'))['crosswalks']; rows=[]
while g<g2-3:
    n=int(ROW*PX); y=lambda z:HI-(np.arange(int((HI-LO)*PX*z))+.5)/PX/z
    def grid(z):
        st=np.clip(g+(np.arange(n*z)+.5)/PX/z,0,K[-1]); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+15,K[0],K[-1]))-RL.at(Q,K,np.clip(st-15,K[0],K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; N=np.c_[-T[:,1],T[:,0]]; return M[None]+N[None]*y(z)[:,None,None]
    X=grid(1); m=X.shape[0]; Y=grid(3); I,x0,z1,k=draw(X); a=I[((z1-Y[...,1])*k).astype(int).clip(0,I.shape[0]-1),((Y[...,0]-x0)*k).astype(int).clip(0,I.shape[1]-1)].astype(int); B=a.reshape(m,3,n,3,3).transpose(0,2,1,3,4).reshape(m,n,9,3); r=B.mean(2)
    wh=(B.min(-1)>240).sum(-1)>=3; ye=((B[...,0]>250)&(B[...,2]<20)).sum(-1)>=3; r[wh]=(255,255,255); r[ye]=(255,190,0)
    o=Image.new('RGB',(n,2*m+22)); o.paste(Image.fromarray(V.photo(X)),(0,17)); o.paste(Image.fromarray(r.astype(np.uint8)),(0,17+m+3)); d=ImageDraw.Draw(o)
    for t in range(int(g//50+1)*50,int(g+ROW),50): d.line(((t-g)*PX,12,(t-g)*PX,22),fill=(255,255,0)); d.text(((t-g)*PX+3,1),'%d'%t,fill=(255,255,0),font=F)
    if g+ROW>K[-1]: d.rectangle(((K[-1]-g)*PX,0,n,2*m+22),fill=(0,0,0))
    d.text((2,1),'aerial | new',fill=(255,255,0),font=F); rows.append(o); g+=ROW
O=Image.new('RGB',(1600,sum(r.height+4 for r in rows))); y_=0
for r in rows: O.paste(r,(0,y_)); y_+=r.height+4
O.save(A[2],quality=90); print(O.size)
