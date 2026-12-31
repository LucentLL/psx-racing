# strips8.py OUTDIR PX YHALF : every road of the lap end to end, 100 m a strip, eight strips a sheet: the photo with the plan's lines on it (yellow, white = light blue, pavement edges red). MARK = places cured in 4.1c
import sys,os; A=sys.argv[1:]; os.environ['PX']=A[1]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont
O=V.lap7.final()[0]; P,H=V.PX,float(A[2]); RW=100.; F=ImageFont.truetype('arialbd.ttf',15); f2=ImageFont.truetype('arial.ttf',12); os.makedirs(A[0],exist_ok=True)
MARK=[('Harris out',1150,1310),('Harris back',1380,1510),('University east',0,30),('University east',995,1150),('University east',1355,1420),
 ('Harris out',405,531),('Harris back',1033,1210),('University west',700,811),('University west',1343,1436),('University west',1560,1719),('University west',1945,1999),('University west',985,995),('University west',1092,1102),
 ('University east',582,646),('University east',884,930),('University east',1758,1886),('University east',2255,2360),('University east',1379,1389),('University east',1486,1496),
 ('Tryon north',148,233),('Tryon north',716,780),('Tryon north',1668,1733),('Tryon north',1796,1870),('Tryon south',250,313),('Tryon south',536,545),('Tryon south',622,632),('Tryon south',1720,1814),
 ('Harris from Clay',345,501),('Harris from Clay',155,165),('University from east',198,270),('University from east',476,574),('Link out',374,386),('Link back',75,86),
 ('Clark Boulevard >',36,41),('Hampton Church Road >',36,42),('Tryon west at 12019 >',34,40),('University south at 11743 >',31,36),('Tryon west at 12431 >',47,53),('University Executive Park Drive >',49,54),('Tryon west at 12784 >',34,40)]
ORDER=['Tryon to Periwinkle','Tryon south','Tryon from Periwinkle','Tryon north','Harris from Clay','Harris out','Harris south end','Harris back','Harris to Clay','Link out','Link back','Ramp in','University from east','University west','University to Ikea','University from Ikea','University east','University beyond']
N=[n for n in ORDER if n in O]+[n for n in O if n not in ORDER and not n.endswith(' <') and O[n].L>45]; I=[]
PF=V.lap7.PF; lap7=V.lap7; LOG=[]; WARN=[]; import roadline as RL
src=open('prof2plan.py',encoding='utf-8').read(); src=src[src.index("nt=lambda r,g:"):src.index("    ARR[nm]=q\n")+len("    ARR[nm]=q\n")]; NS=dict(O=O,PF=PF,np=np,WARN=WARN,LOG=LOG); exec(src,NS); ARR=NS['ARR']   # the same arrows as in the plan
AR=[]; BR=[]
for nm,r in O.items():
    for z,g,cd in ARR.get(nm,()):
        bb=next((q for q in r.band if q[0] is z),None); j=int(np.clip(round(g),0,len(r.g)-2))
        if bb is None: continue
        y=(np.asarray(bb[1],float)[j]+np.asarray(bb[2],float)[j])/2
        if np.isfinite(y): AR.append((r.B.M[j]+r.B.N[j]*y,r.B.T[j],r.B.N[j],cd))
    two=getattr(r,'two',None); w_=PF.Road.own.get(nm,{})
    BR+=[(np.array(p,float),np.array(q,float),'y') for p,q in PF.Road.ybars.get(nm,())]
    BR+=[tuple(RL.at(r.B.M+r.B.N*v,r.g,np.array([u]))[0] for u,v in(p,q))+('w',) for p,q in w_.get('wmark',())]
    if two: continue
    BR+=[(np.array(p,float),np.array(q,float),'w') for e in r.chevrons() for p,q in e[1]]
    for q0,q1,sp,ln in w_.get('wbars',()): BR+=[(r.xy(r.ER+.25)[int(round(q))],r.xy(r.lo2-.1)[int(round(q+ln))],'w') for q in np.arange(q0,q1-ln+.1,sp)]
print(len(AR),'arrows',len(BR),'bars',WARN[:5])
HEAD={8:'w',1:'l',2:'s',3:'ls',4:'r',5:'lr',6:'sr',7:'lsr'}
import json; FM='C:/Users/mcgee/PSXWork/batch1/from_medians/'; T=lambda f: [l.rstrip().split('\t') for l in open(FM+f)][1:]
RG=[np.array(i['ring']+i['ring'][:1],float) for i in json.load(open(FM+'islands_photo.json'))['islands']]; RG=[np.concatenate([np.linspace(p,q,max(2,int(np.hypot(*(q-p))/3)+1)) for p,q in zip(M,M[1:])]) for M in RG]   # MEDIANS' islands, bars and crosswalks: thin green, white, dotted white
SB=[np.array(list(map(float,l[:4]))).reshape(2,2) for l in T('stop_bars_photo.tsv') if len(l)>3]; CW=[(np.array(list(map(float,l[2:6]))).reshape(2,2),float(l[6])) for l in T('crosswalks_photo.tsv') if len(l)>6]
IDX=[]; LL=[]
for R in O.values():
    for l in R.lines():
        M=R.xy(np.asarray(l[0],float))[int(max(0,l[1])):int(l[2])]; M=M[np.isfinite(M).all(1)]
        if len(M)>1: LL.append((M,l[3],l[4],M.min(0),M.max(0)))
for nm in N:
    r=O[nm]; a=0.; e=float(r.L); BEG=len(I)
    while a<e-3:
        b=min(a+RW,e); s,y,X=V.frame(r,a,b,-H,H); im=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(im); lo,hi=X.reshape(-1,2).min(0)-2,X.reshape(-1,2).max(0)+2
        for M,col,ds,mn,mx in LL:
            if (mn>hi).any() or (mx<lo).any(): continue
            k=((M>lo)&(M<hi)).all(1)
            if not k.any(): continue
            for n_,(u,v) in zip(np.flatnonzero(k),V.proj(r,M[k])):
                if a<=u<=b and -H<v<H and not(ds==1 and n_%9>3) and not(ds==2 and n_%4>0): x_,y_=(u-a)*P,(H-v)*P; d.rectangle((x_-1,y_-1,x_+1,y_+1),fill=(255,220,0) if col=='y' else (0,235,255))
        def px(M): return [((u-a)*P,(H-v)*P) for u,v in V.proj(r,np.array(M))]
        for c0,t,n_,cd in AR:
            if (c0>hi).any() or (c0<lo).any(): continue
            C=(255,130,0); l=lambda *q: d.line(px([c0+t*u+n_*v for u,v in q]),fill=C,width=2)
            for h in HEAD[cd]:
                if h=='w': [l((-1.22,v_),(1.22,v_)) for v_ in(-.87,-.29,.29,.87)]
                elif h=='s': l((-1.6,0),(1.6,0)); l((.9,.4),(1.6,0),(.9,-.4))
                else: e_=1 if h=='l' else -1; l((-1.6,0),(.2,0),(.7,.9*e_)); l((.1,.9*e_),(.7,1.1*e_),(1.1,.5*e_))
        for p_,q_,cl in BR:
            if ((p_+q_)/2>hi).any() or ((p_+q_)/2<lo).any(): continue
            d.line(px([p_,q_]),fill=(255,220,0) if cl=='y' else (0,235,255),width=2)
        def pl(M,c,w):
            Q=[z if -30<z[0]<im.width+30 and -30<z[1]<im.height+30 else None for z in px(M)]
            for z0_,z1_ in zip(Q,Q[1:]):
                if z0_ and z1_ and np.hypot(z0_[0]-z1_[0],z0_[1]-z1_[1])<P*9: d.line((*z0_,*z1_),fill=c,width=w)
        near=lambda M: not((M.min(0)>hi).any() or (M.max(0)<lo).any())
        [pl(M,(60,255,60),1) for M in RG if near(M)]
        [pl(np.linspace(M[0],M[1],12),(255,255,255),3) for M in SB if near(M)]
        for M,w_ in CW:
            if not near(M): continue
            t_=M[1]-M[0]; n_=np.array([-t_[1],t_[0]])/max(.1,np.hypot(*t_))*w_/2
            [pl(np.linspace(M[0]+n_*q_,M[1]+n_*q_,12),(255,255,255),1) for q_ in(-1,1)]
        for v in(r.EL,r.ER): [d.point(((g-a)*P,(H-t)*P+q),fill=(255,50,50)) for g,t in zip(r.g,v) if a<=g<=b and np.isfinite(t) and abs(t)<H for q in(0,1)]
        o=Image.new('RGB',(int(RW*P)+6,im.height+22),(20,20,20)); o.paste(im,(3,20)); d=ImageDraw.Draw(o); x0,z0=X[X.shape[0]//2,X.shape[1]//2]; d.text((4,1),'%s %.0f-%.0f m   (%.0f, %.0f)'%(nm,a,b,x0,z0),fill=(255,255,255),font=F)
        for g in range(int(np.ceil(a/10))*10,int(b)+1,10): d.line((3+(g-a)*P,16,3+(g-a)*P,21),fill=(255,255,0))
        m=[(u,v) for q,u,v in MARK if q==nm and u<b and v>a]
        for u,v in m: d.rectangle((3+(max(u,a)-a)*P,21,2+(min(v,b)-a)*P,o.height-2),outline=(255,0,255),width=3); d.text((8+(max(u,a)-a)*P,24),'CURED IN 4.1c',fill=(255,0,255),font=F)
        IDX.append([nm,a,b,len(I)//8,len(I)%8,bool(m)]); [o.save('%s/ch_%s_%04.0f.png'%(A[0],nm.replace(' ','_').replace('>',''),a))] if m else None; I.append(o); a=b
for k in range(0,len(I),8):
    g=I[k:k+8]; w=max(i.width for i in g); h=max(i.height for i in g); o=Image.new('RGB',(2*w+8,4*(h+6)))
    for q,i in enumerate(g): o.paste(i,((q//4)*(w+8),(q%4)*(h+6)))
    o.save('%s/strips_%02d.jpg'%(A[0],k//8),quality=88)
json.dump(IDX,open(A[0]+'/index.json','w')); print(len(I),'strips',(len(I)+7)//8,'sheets',{n:round(O[n].L) for n in N})
