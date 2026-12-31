# solidends.py STRIPS.json OUTPREFIX [kind-prefix] : the photo at both ends of every broken lane line (66 m, the end at the right, 6 m beyond it), lines ending side by side in one panel, twelve panels a picture; over each panel how far back from the end the
# paint runs without a gap (measured on the photo along my line, +-0.6 m) : a broken line shows 9 m gaps, a solid one none.  To see where a line is solid before a stop bar and where it only looks so in my file.
import sys,json,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,numpy as np,roadline as RL; from PIL import Image,ImageDraw,ImageFont
PX=13.; V.PX=PX; F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',14); J=json.load(open(A[0])); L=[o for o in J if o['kind']=='lane line' and o['style']=='broken' and len(o['pts'])>5]; E=[]
for i,o in enumerate(L):
    P=np.array(o['pts'],float)
    for w,Q in(('to',P),('from',P[::-1])):
        k=RL.cum(Q); d=Q[-1]-RL.at(Q,k,np.array([max(0,k[-1]-8)]))[0]; E.append(dict(i=i,o=o,w=w,Q=Q,k=k,p=Q[-1],d=d/np.hypot(*d),m=o[w+'_m']))
G=[]
for e in E:
    n=np.array([-e['d'][1],e['d'][0]])
    for g in G:
        v=e['p']-g[0]['p']
        if e['d']@g[0]['d']>.97 and abs(v@e['d'])<9 and abs(v@n)<12: g.append(e); break
    else: G.append([e])
def meas(e):
    s=np.arange(0,min(60,e['k'][-1]-1),.25); q=e['k'][-1]-s; C=RL.at(e['Q'],e['k'],q); T=RL.at(e['Q'],e['k'],np.minimum(q+1,e['k'][-1]))-RL.at(e['Q'],e['k'],np.maximum(q-1,0)); T/=np.hypot(*T.T)[:,None]; N=np.c_[-T[:,1],T[:,0]]; o=np.arange(-1.5,1.51,.1)
    I=np.asarray(V.photo((C[None]+N[None]*o[:,None,None]))).astype(float).mean(-1); m=np.abs(o)<=.7; c=I[m].max(0)-np.median(I,0); lit=c>.5*np.percentile(c,88); r=0.; gap=0.
    for a,b in zip(s,lit):
        if b: r=a; gap=0
        else: gap+=.25
        if gap>4.5: break
    return r
rows=[]
for g in sorted(G,key=lambda g:(g[0]['o']['road'],g[0]['m'])):
    e=g[0]; e=max(g,key=lambda e:e['k'][-1]); S=66.; W=int(S*PX); H=int(17*PX); s=np.arange(W)/PX-S+6; C0=e['Q'][-1]; Le=min(60,e['k'][-1]); q=e['k'][-1]+np.clip(s,-Le,0); C=RL.at(e['Q'],e['k'],q); T=RL.at(e['Q'],e['k'],np.minimum(q+4,e['k'][-1]))-RL.at(e['Q'],e['k'],np.maximum(q-4,0)); T/=np.hypot(*T.T)[:,None]
    C=C+T*(s-np.clip(s,-Le,0))[:,None]; N=np.c_[-T[:,1],T[:,0]]; mid=np.mean([(x['p']-C0)@N[-1] for x in g]); y=mid+8.5-(np.arange(H)+.5)/PX; im=Image.fromarray(np.clip(np.asarray(V.photo(C[None]+N[None]*y[:,None,None])).astype(float)*1.15,0,255).astype(np.uint8)); d=ImageDraw.Draw(im)
    for x in g: Y=(mid+8.5-(x['p']-C0)@N[-1])*PX; d.line((W-6*PX+4,Y,W-6*PX+16,Y),fill=(0,255,255),width=2)
    o=Image.new('RGB',(W,H+18)); o.paste(im,(0,18)); d=ImageDraw.Draw(o); t='%d %s %s %d: '%(len(rows),e['o']['road'][-22:],e['w'],e['m'])+' '.join('%.0f'%meas(x) for x in sorted(g,key=lambda x:-((x['p']-C0)@N[-1]))); d.text((3,1),t,fill=(255,255,0),font=F)
    for b in range(0,61,10): X=W-(6+b)*PX; d.line((X,12,X,18),fill=(255,255,0)); d.text((X+2,3),str(b),fill=(160,255,160),font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',10))
    rows.append(o); print(t)
for k in range(0,len(rows),12):
    q=rows[k:k+12]; w,h=rows[0].size; O=Image.new('RGB',(2*w+6,h*((len(q)+1)//2)))
    for j,r in enumerate(q): O.paste(r,((j%2)*(w+6),(j//2)*h))
    O.save('%s_%03d.jpg'%(A[1],k),quality=86)
print('done',len(rows))
