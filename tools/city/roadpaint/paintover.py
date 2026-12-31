# paintover.py STRIPS.json SURVEY.pkl OUT.jpg CHAINFIRST FROM TO [PXM 8] [LOW -15] [HIGH 29] : photo bare | the same photo with the paint laid over it in color, to read and to check
import sys,json,pickle,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,street as St,numpy as np,roadline as RL,frames as FR; from scipy.spatial import cKDTree; from PIL import Image,ImageDraw,ImageFont
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); Q,K=FR.line(c,CH,P,A[3]); g,g2=float(A[4]),min(float(A[5]),K[-1])
PX=float(A[6]) if len(A)>6 else 8.; LO=float(A[7]) if len(A)>7 else -15.; HI=float(A[8]) if len(A)>8 else 29.; V.PX=PX; ROW=1600./PX; F=ImageFont.truetype('arialbd.ttf',13); ST=json.load(open(A[0])); Z=pickle.load(open(A[1],'rb'))
gg=np.arange(K[0],K[-1],1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,K[0],K[-1]))-RL.at(Q,K,np.clip(gg-15,K[0],K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]; tr=cKDTree(MM)
AR={'u-turn':[(0,-1.6),(0,1.0),(1.1,1.0),(1.1,-.2)],'left':[(0,-1.6),(0,.2),(.9,1.3)],'right':[(0,-1.6),(0,.2),(-.9,1.3)],'through':[(0,-1.8),(0,1.2)]}
def sy(p): p=np.atleast_2d(np.array(p,float)); k=tr.query(p)[1]; d=p-MM[k]; return np.c_[gg[k]+(d*TT[k]).sum(1),(d*NN[k]).sum(1)]
def dash(p,on,off):
    p=np.array(p,float); k=RL.cum(p); o=[]; t=0.
    while t<k[-1]-.3: u=np.r_[t,k[(k>t)&(k<t+on)],min(k[-1],t+on)]; o.append(RL.at(p,k,u)); t+=on+off
    return o
XW=json.load(open(os.environ.get('MEDF','C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle')+'/crossings.json'))['crosswalks']; rows=[]
SYS=[(o,sy(o['pts'])) for o in ST]
while g<g2-3:
    n=int(ROW*PX); y=HI-(np.arange(int((HI-LO)*PX))+.5)/PX; st=np.clip(g+(np.arange(n)+.5)/PX,0,K[-1]); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+15,K[0],K[-1]))-RL.at(Q,K,np.clip(st-15,K[0],K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; N=np.c_[-T[:,1],T[:,0]]; X=M[None]+N[None]*y[:,None,None]
    ph=Image.fromarray(V.photo(X)); m=X.shape[0]; ov=ph.resize((n*2,m*2)); d=ImageDraw.Draw(ov); pt=lambda q:[((a-g)*PX*2,(HI-b)*PX*2) for a,b in q]
    for kd,p in Z['med']:
        r=sy(np.array(p.exterior.coords)[::4]) if p.geom_type=='Polygon' else None
        if r is not None and r[:,0].max()>g and r[:,0].min()<g+ROW: d.line(pt(np.vstack([r,r[:1]])),fill=(255,255,255),width=2)
    for w in XW:
        a,b=np.array(w['p0']),np.array(w['p1']); u=(b-a)/np.hypot(*(b-a)); v=np.array([-u[1],u[0]])*w['width']/2; d.line(pt(sy([a+v,b+v,b-v,a-v,a+v])),fill=(0,255,0),width=2)
    for o,q in SYS:
        if q[:,0].max()<g or q[:,0].min()>g+ROW: continue
        k_=o['kind']
        if k_=='arrow':
            for sty in o['style'].split():
                w0=np.array(o['pts'][0]); t=np.array(o['dir']); nn=np.array([-t[1],t[0]]); d.line(pt(sy([w0+t*b+nn*a for a,b in AR.get(sty,AR['through'])])),fill=(255,0,255),width=5)
            continue
        if k_=='word': d.text(pt(q)[0],o['style'],fill=(255,0,255),font=F); continue
        col={'broken':(0,255,255),'dots':(150,255,0)}.get(o['style'],(255,40,40)); col=(255,160,0) if k_ in('chevron','yellow','yellow hatching') or o['col']=='y' else (60,120,255) if k_=='stop bar' else col
        for s in(o['dashes'] if 'dashes' in o else {'broken':lambda:dash(o['pts'],3.05,9.14),'dots':lambda:dash(o['pts'],.91,2.74)}.get(o['style'],lambda:[o['pts']])()): d.line(pt(sy(s)),fill=col,width=3)
    o=Image.new('RGB',(n,2*m+20)); o.paste(ph,(0,17)); o.paste(ov.resize((n,m),Image.LANCZOS),(0,17+m+3)); d=ImageDraw.Draw(o)
    for t in range(int(g//10+1)*10,int(g+ROW),10): d.line(((t-g)*PX,12 if t%50==0 else 15,(t-g)*PX,20),fill=(255,255,0)); d.text(((t-g)*PX-10,0),'%d'%t if t%20==0 else '',fill=(255,255,0),font=F)
    if g+ROW>K[-1]: d.rectangle(((K[-1]-g)*PX,0,n,2*m+20),fill=(0,0,0))
    rows.append(o); g+=ROW
O=Image.new('RGB',(1600,sum(r.height+4 for r in rows))); y_=0
for r in rows: O.paste(r,(0,y_)); y_+=r.height+4
O.save(A[2],quality=88); print(O.size)
