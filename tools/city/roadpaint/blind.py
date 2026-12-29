# blind.py OUTFOLDER KEYFILE : photo pages for a second reader who knows no count. Numbered stretches in random order, straight strips, 10 px a meter, travel direction left to right
import json,sys,csv,random,collections,os; OUT,KEY=sys.argv[1:3]; ONLY=sys.argv[3:]; sys.argv=['x','6','14','tmp/one.txt']; open('tmp/one.txt','w').write('')
src=open('ownp.py').read(); a=src.index('    def strip(i,a,b):'); b=src.index('    todo=[]')
from street import *; import mos,strips as SS; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); H=14.; k=10.
import textwrap; exec(textwrap.dedent(src[a:b]).replace('v=H-2-','v=H-1-'))
ft=ImageFont.truetype('arialbd.ttf',17); fs=ImageFont.truetype('arial.ttf',14); fb=ImageFont.truetype('arialbd.ttf',26)
D74=[(int(r['piece']),float(r['s0']),float(r['s1']),'open') for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/DISAGREE.tsv',encoding='utf-8'),delimiter='\t')]
A=[r for r in csv.reader(open('tmp/two10.tsv',encoding='utf-8'),delimiter='\t') if r[0]=='agree' and 60<=int(r[4])-int(r[3])<=260 and r[8]=='S' and int(r[1]) not in {q[0] for q in D74}]
rnd=random.Random(20261229); rnd.shuffle(A); want=[2,2,2,3,3,3,4,4,5,2]; ten=[]; used=set()
for w in want:
    for r in A:
        n=sum(z.startswith('>') for z in r[5].split())
        if n==w and r[2] not in used and int(r[1]) not in {t[0] for t in ten}: ten.append((int(r[1]),float(r[3]),float(r[4]),'known')); used.add(r[2]); break
    else:
        for r in A:
            if sum(z.startswith('>') for z in r[5].split())==w and int(r[1]) not in {t[0] for t in ten}: ten.append((int(r[1]),float(r[3]),float(r[4]),'known')); break
ALL=D74+ten; rnd.shuffle(ALL); print(len(D74),len(ten),len(ALL))
if 'second' in ONLY:
    I2=set(json.load(open('tmp/hold.json')))-{q[0] for q in D74}; D2=[(int(r[1]),float(r[3]),float(r[4]),'open') for r in csv.reader(open('tmp/two10.tsv',encoding='utf-8'),delimiter='\t') if r[0]!='agree' and int(r[1]) in I2]
    B=[(int(r[1]),float(r[3]),float(r[4]),'known') for r in A if int(r[1]) not in {t[0] for t in ten}][:6]; ALL=D2+B; rnd.shuffle(ALL); print('second',len(D2),len(B),round(sum(t[2]-t[1] for t in ALL)))
if {'third','fourth','fifth'}&set(ONLY):   # list in tmp/blind_todo.tsv: piece s0 s1; known ones: other pieces than before
    seen=set(); [seen.add((int(q[1]),round(float(q[2])))) for f in('tmp/blind_key.tsv','tmp/blind_key2.tsv','tmp/blind_key3.tsv','tmp/blind_key4.tsv') if os.path.exists(f) and f!=KEY for q in csv.reader(open(f,encoding='utf-8'),delimiter='\t')]
    D2=[(int(q[0]),float(q[1]),float(q[2]),'open') for q in csv.reader(open('tmp/blind_todo.tsv',encoding='utf-8'),delimiter='\t') if (int(q[0]),round(float(q[1]))) not in seen]
    G=[r for r in csv.reader(open('tmp/two10b.tsv',encoding='utf-8'),delimiter='\t') if r[0]=='agree' and 50<=int(r[4])-int(r[3])<=200 and r[8]=='S' and int(r[1]) not in {q[0] for q in D2} and (int(r[1]),int(r[3])) not in seen]
    rnd.shuffle(G); B=[(int(r[1]),float(r[3]),float(r[4]),'known') for r in G[:6]]; ALL=D2+B; rnd.shuffle(ALL); print(len(D2),len(B),round(sum(t[2]-t[1] for t in ALL)))
if 'batch' in ONLY:   # batch N TODO : folder N, numbers from (N-1)*100+1, stretches of the file TODO, controls = my count fixed by the machine
    BN=int(ONLY[1]); import glob; rnd=random.Random(20261229+BN); seen=set(); [seen.add((int(q[1]),round(float(q[2])))) for f in glob.glob('tmp/blind_key*.tsv') if os.path.abspath(f)!=os.path.abspath(KEY) for q in csv.reader(open(f,encoding='utf-8'),delimiter='\t')]
    D2=[(int(q[0]),float(q[1]),float(q[2]),'open') for q in csv.reader(open(ONLY[2],encoding='utf-8'),delimiter='\t')]; ASK={int(q[0]) for q in csv.reader(open('tmp/ask.tsv',encoding='utf-8'),delimiter='\t')}
    G=[r for r in csv.reader(open('tmp/two12.tsv',encoding='utf-8'),delimiter='\t') if r[0]=='fits, number fixed' and 45<=int(r[4])-int(r[3])<=160 and int(r[1]) not in ASK and (int(r[1]),int(r[3])) not in seen]
    rnd.shuffle(G); B=[(int(r[1]),float(r[3]),float(r[4]),'known') for r in G[:6]]; ALL=D2+B; rnd.shuffle(ALL); print('batch',BN,len(D2),len(B),round(sum(t[2]-t[1] for t in ALL)))
EX=[(1413,0.,110.,'ex'),(13652,0.,85.,'ex')]
def cell(no,i,s0,s1,a,b,part,parts):
    """one strip with its title bar: number, metres from the stretch's own start, end marks, 10 m scale, north"""
    L=cum(c.P[i])[-1]; im=SS.opened(strip(i,a,b)); w=im.width; o=Image.new('RGB',(w,im.height+44),(20,20,20)); o.paste(im,(0,44)); d=ImageDraw.Draw(o)
    d.text((4,2),'No. %s'%no+(' (part %d of %d)'%(part,parts) if parts>1 else ''),font=ft,fill=(255,255,255))
    x0,x1=(max(s0,a)-a)*k,(min(s1,b)-a)*k; d.rectangle([x0,38,x1,43],fill=(255,255,255))
    if a<=s0<=b: d.line([x0,24,x0,43],fill=(255,255,255),width=2); d.text((x0+4,22),'start',font=fs,fill=(255,255,255))
    if a<=s1<=b: d.line([x1-1,24,x1-1,43],fill=(255,255,255),width=2); d.text((x1-30,22),'end',font=fs,fill=(255,255,255))
    for q in range(20,int(s1-s0),20):
        x=(s0+q-a)*k
        if 60<x<w-60 and x1-x>50 and x-x0>50: d.line([x,32,x,38],fill=(200,200,200)); d.text((x-10,18),'%d m'%q,font=fs,fill=(200,200,200))
    Q=c.P[i]; m=(a+b)/2; t=tan(Q,m); n=np.array([-t[1],t[0]]); nx,ny=t[1],-n[1]; X,Y=w-24,68
    d.ellipse([X-19,Y-19,X+19,Y+19],fill=(20,20,20)); d.line([X-13*nx,Y-13*ny,X+13*nx,Y+13*ny],fill=(255,255,255),width=2); px,py=-ny,nx
    d.polygon([(X+16*nx,Y+16*ny),(X+6*nx+6*px,Y+6*ny+6*py),(X+6*nx-6*px,Y+6*ny-6*py)],fill=(255,255,255)); d.text((X-40,Y-8),'N',font=ft,fill=(255,255,255))
    return o
def arrow(no):
    h=int(2*H*k)+44; o=Image.new('RGB',(58,h),(20,20,20)); d=ImageDraw.Draw(o); y=44+(H-1)*k; d.line([6,y,44,y],fill=(255,210,0),width=6); d.polygon([(54,y),(38,y-11),(38,y+11)],fill=(255,210,0)); return o
def pages(items,name,RWM=150.,per=7):
    rows=[]; cur=[]; wd=0
    for no,(i,s0,s1,kd) in items:
        L=cum(c.P[i])[-1]; a,b=max(0,s0-8),min(L,s1+8); n=max(1,int(np.ceil((b-a)/RWM)))
        for q in range(n):
            u,v=a+(b-a)*q/n,a+(b-a)*(q+1)/n; w=int((v-u)*k)+58+12
            if cur and wd+w>RWM*k+58+12: rows.append(cur); cur=[]; wd=0
            cur.append((no,i,s0,s1,u,v,q+1,n)); wd+=w
    if cur: rows.append(cur)
    print(name,len(rows),'rows'); wh=[]
    for z in range(0,len(rows),per):
        g=rows[z:z+per]; hh=int(2*H*k)+44; im=Image.new('RGB',(int(RWM*k)+72,len(g)*(hh+10)+34),(60,60,60)); d=ImageDraw.Draw(im); y=34
        for r_ in g:
            x=0
            for t in r_: im.paste(arrow(t[0]),(x,y)); s=cell(*t); im.paste(s,(x+58,y)); x+=58+s.width+12
            y+=hh+10
        d.rectangle([10,12,10+10*k,18],fill=(255,255,255)); d.text((20+10*k,5),'10 m (33 ft)      yellow arrow = direction of travel',font=fs,fill=(255,255,255)); f=OUT+'/%s_%02d.jpg'%(name,z//per+1); im.save(f,quality=90); wh+=[(t[0],os.path.basename(f)) for r_ in g for t in r_]; print(f,im.size,flush=True)
    return wh
os.makedirs(OUT,exist_ok=True)
if not ONLY or 'ex' in ONLY: pages([('Example %d'%(j+1),e) for j,e in enumerate(EX)],'example')
if not ONLY or {'main','second','third','fourth','fifth','batch'}&set(ONLY):
    NR={'second':(101,'2'),'third':(201,'3'),'fourth':(301,'4'),'fifth':(401,'5')}.get(ONLY[0] if ONLY else '',(1,'')) if 'batch' not in ONLY else ((BN-1)*100+1,str(BN)); it=list(enumerate(ALL,NR[0])); wh=collections.OrderedDict()
    csv.writer(open(KEY,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([(no,)+t for no,t in it])
    for no,f in pages(it,'page'+NR[1]): wh.setdefault(no,[]).append(f)
    H_=['stretch','page','lanes_with_arrow','lanes_against_arrow','middle','turn_lanes_at_start_left','turn_lanes_at_start_right','turn_lanes_at_end_left','turn_lanes_at_end_right','parking_or_bike_lane','share_seen_percent','sure','remark']
    csv.writer(open(OUT+'/table%s.tsv'%NR[1],'w',newline='',encoding='utf-8'),delimiter='\t').writerows([H_]+[[no,' '.join(dict.fromkeys(wh[no]))]+['']*11 for no,_ in it])
