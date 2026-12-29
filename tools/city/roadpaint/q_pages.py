# ten_pages.py cover|need|draw OUT.. : straight strips of the photo along the streets of lanes_ten.tsv, both halves of a divided street in one strip, 200 m a row; labels piece:station only, nothing of our own drawn in
import csv,collections,sys,os; M=sys.argv[1]; AR=sys.argv[2:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import mos
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); # QUEUE version: N0-N1 = rows of READ_QUEUE.tsv; needed = pieces of these rows whose waiting curb no reading covers yet
_B='C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/'; N0,N1=map(int,os.environ['QROWS'].split('-')); QR=[r for r in csv.DictReader(open(_B+'READ_QUEUE.tsv',encoding='utf-8'),delimiter='\t') if N0<=int(r['nr'])<=N1]
_rd=collections.defaultdict(list)
for r in csv.reader(open('rd10_all.tsv',encoding='utf-8'),delimiter='\t'):
    if '?' not in r[3]: _rd[int(r[0])].append((float(r[1]),float(r[2])))
_qp={int(p):r['street'] for r in QR for p in r['pieces'].split()}; need=collections.OrderedDict(); R=[]; OPEN=collections.Counter()
for r in csv.DictReader(open(_B+'ORDER_v3.tsv',encoding='utf-8'),delimiter='\t'):
    i=int(r['piece'])
    if i not in _qp or r['status']!='read': continue
    x,y=float(r['s0']),float(r['s1']); cv=sum(max(0,min(y,q)-max(x,p)) for p,q in _rd[i])
    if cv<.6*(y-x): need.setdefault(i,_qp[i]); OPEN[_qp[i]]+=y-x
def mids(i,st=20.): Q=c.P[i]; L=cum(Q)[-1]; s=np.arange(min(5,L/2),L,st); return s,at(Q,s)
EXTRA=set(open('qnames.txt',encoding='utf-8').read().split('\n'))-{''} if os.path.exists('qnames.txt') else set()   # streets of the queue
# twin: the other half of the same name running the other way within 45 m
cell=collections.defaultdict(list); NMS=set(need.values())|EXTRA
for i,e in enumerate(c.E):
    if (e['name'] in NMS) and not e['link']:
        s,p=mids(i,10.)
        for a,q in zip(s,p): cell[(e['name'],int(q[0]//50),int(q[1]//50))].append((i,a,q))
def beside(i,q,t):
    n=np.array([-t[1],t[0]]); b=None
    for dx in(-1,0,1):
        for dz in(-1,0,1):
            for j,a,z in cell.get((c.E[i]['name'],int(q[0]//50)+dx,int(q[1]//50)+dz),()):
                if j==i: continue
                w=z-q
                if abs(w@t)<6 and 4<abs(w@n)<45 and (b is None or abs(w@n)<abs(b[2])): b=(j,a,float(w@n))
    return b
IX=[(f,x,z,m,p) for f,x,z,m,p in mos.J.IX if p/m>5.9]
G=collections.defaultdict(list)
for k,(f,x,z,m,p) in enumerate(IX):
    for a in range(int((x-m/2)//200),int((x+m/2)//200)+1):
        for b in range(int((z-m/2)//200),int((z+m/2)//200)+1): G[(a,b)].append((x,z,m))
def has(q,r=22): return any(max(abs(q[0]-x),abs(q[1]-z))<m/2-r for x,z,m in G.get((int(q[0]//200),int(q[1]//200)),()))
# rows: a piece covers its twin's stretch
done=collections.defaultdict(list); rows=[]
for i in sorted(need,key=lambda i:(need[i],-cum(c.P[i])[-1])):
    s,p=mids(i,10.); L=cum(c.P[i])[-1]; free=[]
    for a,q in zip(s,p):
        if any(x-6<=a<=y+6 for x,y in done[i]): continue
        free.append(a); b=beside(i,q,tan(c.P[i],a))
        if b: done[b[0]].append((b[1]-5,b[1]+5))
    # stretches of free stations
    if not free: continue
    a=b=free[0]
    for x in free[1:]+[1e9]:
        if x-b>25:
            if b-a>=10: rows.append((i,max(0,a-5),min(L,b+5)))
            a=x
        b=x
tot=sum(b-a for _,a,b in rows); cov=[has(at(c.P[i],[s])[0]) for i,a,b in rows for s in np.arange(a,b,20.)]; print('pieces needed',len(need),'rows',len(rows),'%.1f km'%(tot/1000),'photo there %.0f %%'%(100*np.mean(cov)))
import json; json.dump(rows,open('tmp/ten_rows.json','w'))
if M=='cover':
    by=collections.defaultdict(lambda:[0,0])
    for i,a,b in rows:
        for s in np.arange(a,b,20.): w=by[c.E[i]['name']]; w[0]+=1; w[1]+=has(at(c.P[i],[s])[0])
    for k,(n,h) in by.items(): print('%-32s'%k,'strips %.1f km'%(n*.02),'photo %.0f %%'%(100*h/n),'curb waiting unread %.1f km'%(OPEN[k]/1000),sum(1 for v in need.values() if v==k),'pieces')
    json.dump([list(at(c.P[i],[s])[0]) for i,a,b in rows for s in np.arange(a,b,20.) if not has(at(c.P[i],[s])[0])],open('tmp/q_nophoto.json','w'))
# ---- draw STREETNAME PREFIX [HALF] : pages of 7 rows
if M=='draw':
    from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
    import strips as SS; nm,pre=AR[:2]; H=float(AR[2]) if len(AR)>2 else 21.; k=6.; RW=200.; ft=ImageFont.truetype('arialbd.ttf',14); V='C:/Users/mcgee/PSXWork/lanes145/paint/v/'
    bad=collections.defaultdict(list)
    for r in R:
        pass
    def strip(i,a,b):
        Q=c.P[i]; W=int((b-a)*k); Hh=int(2*H*k); I=np.zeros((Hh,W,3),np.uint8); s=a+(np.arange(W)+.5)/k; ctr=at(Q,s); d=at(Q,np.minimum(s+4,cum(Q)[-1]))-at(Q,np.maximum(s-4,0)); d/=np.hypot(d[:,0],d[:,1])[:,None]+1e-9; n=np.c_[-d[:,1],d[:,0]]; v=H-(np.arange(Hh)+.5)/k
        for x0 in range(0,W,240):
            x1=min(W,x0+240); m=ctr[(x0+x1)//2]; M=2*(H+24); N=int(M*7); im,_=mos.pmos(m[0],m[1],M,N); A=np.asarray(im.convert('RGB')).astype(np.float32); q=N/M
            X=ctr[None,x0:x1,0]+v[:,None]*n[None,x0:x1,0]; Z=ctr[None,x0:x1,1]+v[:,None]*n[None,x0:x1,1]; u=(X-m[0]+M/2)*q-.5; w=(m[1]+M/2-Z)*q-.5
            for t in range(3): I[:,x0:x1,t]=np.clip(map_coordinates(A[...,t],[w,u],order=1,mode='nearest'),0,255)
        return Image.fromarray(I)
    todo=[]
    for i,a,b in rows:
        if c.E[i]['name']!=nm: continue
        o=[(max(a,x-15),min(b,y+15)) for x,y in bad.get(i,[])]+[(a,b)]*(not bad.get(i)); o=sorted(x for x in o if x[1]-x[0]>12); g=[]
        for x,y in o:
            if g and x<g[-1][1]+40: g[-1][1]=max(y,g[-1][1])
            else: g.append([x,y])
        for x,y in g:
            n=max(1,int(np.ceil((y-x)/RW))); todo+=[(i,x+(y-x)*q/n,x+(y-x)*(q+1)/n) for q in range(n)]
    # short stretches share a row
    pg=[]; cur=[]; wd=0
    for t in todo:
        w=(t[2]-t[1])*k+14
        if cur and wd+w>RW*k+20: pg.append(cur); cur=[]; wd=0
        cur.append(t); wd+=w
    if cur: pg.append(cur)
    print(nm,'%.1f km'%(sum(b-a for _,a,b in todo)/1000),len(todo),'stretches',len(pg),'rows')
    sel=range(len(pg)) if len(AR)<4 else range(*map(int,AR[3].split('-'))); part=[pg[j] for j in sel if j<len(pg)]
    for z in range(0,len(part),7):
        g=part[z:z+7]; Hh=int(2*H*k); im=Image.new('RGB',(int(RW*k)+20,len(g)*(Hh+20)),(0,0,0)); D=ImageDraw.Draw(im); y=0
        for r_ in g:
            x=0
            for i,a,b in r_:
                s=SS.opened(strip(i,a,b)); im.paste(s,(x,y+18)); e=c.E[i]; D.text((x+2,y+1),'%d: %.0f-%.0f%s'%(i,a,b,' 1way>' if e['oneway'] else ''),font=ft,fill=(255,255,0))
                for q in range(int(a//50+1)*50,int(b)+1,50): D.line([(x+(q-a)*k,y+12),(x+(q-a)*k,y+18)],fill=(0,255,255)); D.text((x+(q-a)*k+3,y+3),str(q),font=ft,fill=(0,255,255))
                D.line([(x,y+18+Hh//2),(x+5,y+18+Hh//2)],fill=(255,0,0),width=2); x+=s.width+14
            y+=Hh+20
        f=V+'%s_%02d.jpg'%(pre,z//7+1); im.save(f,quality=90); print(f,im.size)
