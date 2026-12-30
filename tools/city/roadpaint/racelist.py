# racelist.py list | draw FOLDERNO OUTDIR : the reader sheets for the race routes: every piece a race runs over (no freeway, no ramp) whose number of lanes is not read over its whole length.
# list: writes tmp/race_sheets.tsv (one row per strip: folder, picture, row, street, piece, from, to, part, parts, readers) and tmp/race_sheets_sum.txt. Folders of 60 to 80 strips; a street is only divided when it is longer than a folder.
# draw: the pictures of one folder as folder10.py makes them (12 px a meter, 13 m to each side, photo above, gray below, ruler outside, nothing drawn on the photo), pieces.tsv and RULES.txt. Two readers who know nothing of each other get the same folder.
# First line printed: how much of the race routes the list holds, and what it leaves out by name.
import sys,json,csv,collections,os; AV=sys.argv; sys.argv=['x']; import streetnum as S,numpy as np; from street import at,tan,cum
c=S.city(); RA=set(json.load(open('race_all.json'))); FT=80; MAXM=118.; W=1500; k=12.; LM=46; NR=3; V=13.
PR=['tw2','tw3t','tw4','tw5t','tw6','ow1','ow2','ow3','ow4','r1','r2','r3','xw2','xw3','xw4','mw2','mw3','mw4','mw5','mw6','tw7t','ow5','xw5']
prof=lambda e:PR[e['prof']] if e['prof']<len(PR) else ''; multi=lambda e:prof(e) not in('tw2','ow1','r1'); mw=lambda e:prof(e)[:2]=='mw'
if AV[1]=='list':
    A=[e for e in c.E if e['i'] in RA and not e['link'] and not mw(e)]; lost=[i for i in RA if i>=len(c.E)]
    if lost: sys.exit('STOP: %d race pieces are not in the street file: %s'%(len(lost),lost[:10]))
    B=S.mine(c,[e['i'] for e in A]); Q=[]; K=collections.Counter(); tot=sum(c.L[e['i']] for e in A)
    for e in A:
        i=e['i']; L=c.L[i]; v=B[i]; un=[z[0] is None or (z[0]!='X' and not e['oneway'] and z[1] is None) for z in v]; u=L*sum(un)/len(un)
        if not multi(e): K['(in the list) one lane a side in today\'s plan']+=L
        if (e['name'] or '')[:7]=='Eastway': K['Eastway, read by two']+=L; continue
        r=2 if u>max(3.,.05*L) else 1; K['readers %d'%r]+=L; Q.append((e['name'] or 'no name',i,L,r))
    # order: a street with its pieces along its own direction; long streets first, short ones fill the folders
    st=collections.defaultdict(list)
    for nm,i,L,r in Q: st[nm,r].append(i)
    def along(ids):
        P=np.array([at(c.P[i],[c.L[i]/2])[0] for i in ids]); M=P-P.mean(0); d=np.linalg.svd(M,full_matrices=False)[2][0] if len(ids)>1 else np.array([0,-1.]); d=d if abs(d[1])<abs(d[0]) and d[0]>0 or abs(d[1])>=abs(d[0]) and d[1]<0 else -d; return [ids[j] for j in np.argsort(M@d)]
    def strips(i): L=c.L[i]; n=max(1,int(np.ceil(L/MAXM))); return [(i,L*z/n,L*(z+1)/n,z+1,n) for z in range(n)]
    G=[]   # (street, readers, strips), each no longer than a folder
    for (nm,r),ids in st.items():
        cur=[]
        for i in along(ids):
            t=strips(i)
            if cur and len(cur)+len(t)>FT: G.append((nm,r,cur)); cur=[]
            cur=cur+t
        G.append((nm,r,cur))
    F=[]
    for g in sorted(G,key=lambda g:-len(g[2])):
        for f in F:
            if f[0]==g[1] and f[1]+len(g[2])<=FT: f[1]+=len(g[2]); f[2].append(g); break
        else: F.append([g[1],len(g[2]),[g]])
    F.sort(key=lambda f:-f[0]); o=[]; sm=[]
    for n,(r,_,gs) in enumerate(F,1):
        pic=0
        for nm,_,t in gs:
            rows=[]   # the strips in rows, three rows a picture, a new picture for every street
            for z in t:
                w=int((z[2]-z[1])*k)+LM+20
                if rows and rows[-1][0]+w<=W: rows[-1][0]+=w; rows[-1][1].append(z)
                else: rows.append([w,[z]])
            for y,(w,zs) in enumerate(rows): o+=[(n,pic+y//NR+1,y%NR+1,nm,z[0],round(z[1],2),round(z[2],2),z[3],z[4],r) for z in zs]
            pic+=-(-len(rows)//NR)
        t=[z for g in gs for z in g[2]]; sm.append('folder %d: %d reader%s | %d pictures | %d strips | %d pieces | %.1f km | %s'%(n,r,'s' if r>1 else '',pic,len(t),len({z[0] for z in t}),sum(z[2]-z[1] for z in t)/1000,', '.join('%s %.1f km'%(g[0],sum(z[2]-z[1] for z in g[2])/1000) for g in gs)))
    h='race routes without freeways and ramps: %.1f km, %d pieces | in the list %.1f km (%.0f %%), %d pieces | left out: %s'%(tot/1000,len(A),sum(q[2] for q in Q)/1000,100*sum(q[2] for q in Q)/tot,len(Q),', '.join('%s %.1f km'%(a,b/1000) for a,b in K.items()))
    csv.writer(open('tmp/race_sheets.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('folder','picture','row','street','piece','from','to','part','parts','readers')]+o); open('tmp/race_sheets_sum.txt','w',encoding='utf-8').write('\n'.join([h]+sm)); print('\n'.join([h]+sm))
if AV[1]=='draw':
    import mos; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates,gaussian_filter
    n,OUT=AV[2:4]; R=[r for r in csv.DictReader(open(os.environ.get('SHEETS','tmp/race_sheets.tsv'),encoding='utf-8'),delimiter='\t') if r['folder']==n]; os.makedirs(OUT,exist_ok=True); FN=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',15); FB=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',17); H=int(2*V*k); RH=2*H+34; held=0.; tot=0.; bad=[]
    if not R: sys.exit('STOP: no folder '+n)
    for p in range(1,max(int(r['picture']) for r in R)+1):
        g=[r for r in R if int(r['picture'])==p]; im=Image.new('RGB',(W,max(int(r['row']) for r in g)*(RH+10)),(255,255,255)); d=ImageDraw.Draw(im); X0=collections.Counter()
        for r in g:
            i=int(r['piece']); a,b=float(r['from']),float(r['to']); y=int(r['row'])-1; x0=X0[y]; X0[y]+=int((b-a)*k)+LM+20; L=c.L[i]; P=c.P[i]; n0=int(r['parts'])
            st=np.arange(a,b,1/k); q=np.array(at(P,st)); u=np.arange(max(a,.1),b,2.) if b-max(a,.1)>.2 else np.array([(a+b)/2]); T=np.array([tan(P,min(max(z,.8),L-.8)) if L>1.7 else tan(P,L/2) for z in u]); t=np.c_[np.interp(st,u,T[:,0]),np.interp(st,u,T[:,1])]; t/=np.hypot(*t.T)[:,None]; nn=np.c_[-t[:,1],t[:,0]]
            v=np.arange(V,-V,-1/k)[:H]; X=q[None,:,0]+v[:,None]*nn[None,:,0]; Z=q[None,:,1]+v[:,None]*nn[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
            A=np.stack([map_coordinates(ph[...,j],[((m[1]+M/2)-Z)*N/M,(X-(m[0]-M/2))*N/M],order=1) for j in range(3)],-1); mid=A[int(H*.2):int(H*.8)]; miss=float((abs(mid-[60,0,0]).sum(-1)<6).mean()); held+=(b-a)*(1-miss); tot+=b-a
            if miss>.01: bad.append((i,round(a),round(b),round(miss,2)))
            Lm=A.mean(-1); mu=gaussian_filter(Lm,15); sd=np.sqrt(gaussian_filter((Lm-mu)**2,15))+4; Y=y*(RH+10); xx=x0+LM
            im.paste(Image.fromarray((255*(A.clip(0,255)/255)**.7).astype('u1')),(xx,Y+30)); im.paste(Image.fromarray(np.clip(128+(Lm-mu)/sd*45,0,255).astype('u1')).convert('RGB'),(xx,Y+32+H)); d.rectangle((xx,Y,xx+len(st)-1,Y+29),fill=(0,0,0))
            d.text((xx+3,Y+1),'%d'%i+('  part %s of %d'%(r['part'],n0) if n0>1 else ''),fill=(255,255,255),font=FB) if len(st)>150 else d.text((x0+2,Y+1),'%d'%i,fill=(0,0,0),font=FB)
            for z in range(int(np.ceil(a/5)*5),int(b)+1,5):
                h=xx+(z-a)*k; d.line((h,Y+23 if z%10 else Y+19,h,Y+29),fill=(255,255,0))
                if z%10==0 and (h-xx>150 or len(st)<=150) and h<xx+len(st)-8: d.text((h-8,Y+3),'%d'%z,fill=(255,255,0),font=FN)
            for T0 in(Y+30,Y+32+H):
                h=T0+V*k; d.line((x0+8,h,x0+30,h),fill=(200,120,0),width=4); d.polygon([(x0+28,h-7),(x0+41,h),(x0+28,h+7)],fill=(200,120,0))
                for z in range(-12,13,2): d.line((xx-5,T0+(V-z)*k,xx-1,T0+(V-z)*k),fill=(0,0,0))
        im.save('%s/road_%02d.jpg'%(OUT,p),quality=90)
    ps=list(dict.fromkeys((int(r['piece'])) for r in R)); csv.writer(open(OUT+'/pieces.tsv','w',newline=''),delimiter='\t').writerows([('piece','length_m')]+[(i,round(c.L[i],1)) for i in ps])
    if os.environ.get('STRIPS'): csv.writer(open(OUT+'/pieces.tsv','w',newline=''),delimiter='\t').writerows([('piece','from_m','to_m')]+[(r['piece'],round(float(r['from']),1),round(float(r['to']),1)) for r in R])
    t=open('C:/Users/mcgee/PSXWork/lanecount10/RULES.txt',encoding='utf-8').read(); q='- eastway_01.jpg, eastway_02.jpg and so on: the whole street, piece after piece, from north to south. The photos are straightened, so that the road runs from left to right.'
    if q not in t: sys.exit('STOP: the line about the pictures is not in RULES.txt')
    open(OUT+'/RULES.txt','w',encoding='utf-8').write(t.replace(q,'- road_01.jpg, road_02.jpg and so on: several streets, one after the other, piece after piece. The photos are straightened, so that the road runs from left to right.').replace('- sure: yes or no. "No" is a useful answer.','- sure: yes, no, with or against. "with" = only the count with the arrow is sure, "against" = only the count against it is sure (for example when the edge of the picture cuts the other side off). "No" is a useful answer.').replace(*(('- pieces.tsv: the list of all pieces with their length in meters. Your answer must cover every piece from 0 to its full length.','- pieces.tsv: the list of all stretches: piece, from and to on the ruler, in meters. Your answer must cover every stretch from its first to its last meter.') if os.environ.get('STRIPS') else ('',''))).replace('COUNT THE LANES OF ONE STREET','COUNT THE LANES OF THESE STREETS').replace('Neighboring pieces belong to the same road','Neighboring pieces mostly belong to the same road'))
    import shutil; shutil.copy('C:/Users/mcgee/PSXWork/lanecount10/example_01.jpg',OUT+'/example_01.jpg'); print('folder %s: %.0f of %.0f m on photos (%.1f %%), %d pieces, %d pictures; photo missing at: %s'%(n,held,tot,100*held/tot,len(ps),p,bad))
