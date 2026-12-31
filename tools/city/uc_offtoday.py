# uc/offtoday.py DATA_IN DATA_OUT TILELIST : away from the lap today's game stays (12-30 20:30), also for the street file. Every street that touches none of the lap's tiles gets back today's line,
# crossing, heights, lanes and every record of the street file's other parts; piece numbers stay. New pieces of other places (25574..25580) become the back half of a quiet street that is cut in two on its own line, so no car meets a street that is not painted.
import sys,struct,shutil,os,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F,todaycity
from shapely.geometry import LineString,Point
A,B,TL=sys.argv[1:4]; k=F.Kit(A); t=todaycity.city(); LAB='C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_'; NE0=len(t.E); NN0=len(t.N); DEAD=list(range(25574,25581)); DN=list(range(20568,20573))
tl={tuple(map(int,l.split(','))) for l in open(TL) if l.strip()}
def tiles(P):
    q=np.asarray(P); o=set()
    for a,b in zip(q,q[1:]):
        m=max(1,int(np.hypot(*(b-a))//4)); o|={(int(x//256),int(z//256)) for x,z in (a+(b-a)*i/m for i in range(m+1))}
    return o
on=lambda P:bool(tiles(P)&tl); BACK={20375}                      # inside the tiles, but beyond the lap's end
off={e for e in range(NE0) if not on(k.P[e]) and not on(t.P[e])}|BACK; print(len(off),'old pieces off the tiles,',NE0-len(off),'on them'); assert all(on(k.P[e]) for e in range(25581,len(k.E)))
gone=off|set(DEAD); n_line=n_h=0; relen=[]
for e in off:
    if t.E[e]!=k.E[e] or t.P[e].shape!=k.P[e].shape or np.abs(t.P[e]-k.P[e]).max()>.001:
        n_line+=1
        if abs(F.cum(t.P[e])[-1]-F.cum(k.P[e])[-1])>.004: relen.append(e)
    a,b=t.H.get(e),k.H.get(e); n_h+=not((a is None)==(b is None) and (a is None or len(a[0])==len(b[0]) and (a[0]==b[0]).all() and a[1]==b[1]))
    assert t.names[t.E[e][2]]==k.names[k.E[e][2]]; k.E[e]=list(t.E[e]); k.E[e][2]=k.name(t.names[t.E[e][2]]); k.P[e]=t.P[e].copy(); k.LS[e]=t.LS[e]
    if a is None: k.H.pop(e,None)
    else: k.H[e]=(a[0].copy(),list(a[1]))
at_={}
for e,r in enumerate(k.E):
    if e in DEAD: continue
    for q in r[:2]: at_.setdefault(q,set()).add(e)
nn=0
for q in range(NN0):
    s=at_.get(q,set())
    if s and s<=off and k.N[q]!=t.N[q]: k.N[q]=list(t.N[q]); nn+=1
# 1664, North Tryon beyond Harris: the lap's line up to 40 m from the lap's crossing (its outline lies on it), today's from 110 m on
k.N[2640]=list(t.N[2640]); A_,B_=k.P[1664].copy(),t.P[1664]; LA,LB=LineString(A_),LineString(B_); s=np.unique(np.r_[F.cum(A_)[F.cum(A_)<110],np.arange(40,110.1,5)]); P=[]
for x in s: a=np.array(F.at(A_,x)); b=np.array(LB.interpolate(LB.project(Point(a))).coords[0]); w=np.clip((x-40)/70,0,1); w=w*w*(3-2*w); P.append(a+(b-a)*w)
s0=LB.project(Point(P[-1])); P=np.array(P+[p for p,c in zip(B_,F.cum(B_)) if c>s0+1]); P[0]=k.N[2639][:2]; P[-1]=k.N[2640][:2]; k.P[1664]=P; k.E[1664][12]=len(P); print('1664: today\'s line from %.0f m on'%s0)
print(n_line,'lines back,',n_h,'height rows back,',nn,'crossings back,',len(relen),'pieces with another length')
for e in range(len(k.E)):                                          # every piece ends in its crossing
    if e in DEAD: continue
    for i,q in((0,k.E[e][0]),(-1,k.E[e][1])):
        p=k.P[e][i]
        d=np.hypot(*(np.array(k.N[q][:2])-p)); d0=np.hypot(*(np.array(t.N[q][:2])-t.P[e][i])) if e<NE0 and q<NN0 else 0
        if d>.05 and d>d0+.02: print('LOOK: piece',e,k.names[k.E[e][2]],'ends %.2f m from node %d'%(d,q),'(today %.2f)'%d0)
# lane plans, walks
for q in k.lane:
    a=[bytes(x) for x in F.PE.lane_records(open(LAB+q+'.bytes','rb').read())[0]]; m=0
    for e in off:
        if bytes(k.lane[q][0][e])!=a[e]: k.lane[q][0][e]=a[e]; m+=1
    print(q,m,'records back')
w0=[bytes(x) for x in F.PE.walk_records(open(LAB+'walkplan.bytes','rb').read())]; m=0
for e in off:
    n1,s1,d,pv=k.strip[e]; n0,s0=struct.unpack_from('<Hf',w0[e],0); k.walk[e]=w0[e]
    if n0!=n1 or abs(s0-s1)>1e-4: j=[min(n1-1,int((i+.5)*n1/n0)) for i in range(n0)] if n1 else []; k.strip[e]=(n0,s0,b''.join(d[4*x:4*x+4] for x in j) if n1 else bytes(4*n0),pv); m+=1
print('walk strips on another grid:',m)
# the parts of the street file: records of these pieces as today, the others as they are
def recs(b,off_,fmt): n,=struct.unpack_from('<i',b,off_); z=struct.calcsize(fmt); return [struct.unpack_from(fmt,b,off_+4+z*i) for i in range(n)],off_+4+z*n
def mix(tag,mine,todays,key):
    keep=[r for r in mine if not key(r)]; back=[r for r in todays if key(r)]; was=[r for r in mine if key(r)]; print(tag,'records',len(mine),'->',len(keep)+len(back),'| went:',len(set(was)-set(back)),'came:',len(set(back)-set(was))); return keep,back
def order(mine,keep,back,ei):                                      # in the file's own order when it is by piece
    return sorted(keep+back,key=lambda r:r[ei]) if [r[ei] for r in mine]==sorted(r[ei] for r in mine) else keep+back
P_=lambda f,R:struct.pack('<i',len(R))+b''.join(struct.pack(f,*r) for r in R)
for tag,fmt,ei in((b'SPAN','<iff',0),(b'TAGN','<IIIBfif',5),(b'CULV','<Iififff',3),(b'LENT','<ifbf',0),(b'BRST','<iI',0),(b'ADVS','<iB',0)):
    m,o1=recs(k.S[tag],0,fmt); u,o2=recs(t.S[tag],0,fmt); K,Bk=mix(tag.decode(),m,u,lambda r:r[ei] in gone); 
    if set(K+Bk)!=set(m): k.S[tag]=P_(fmt,order(m,K,Bk,ei))+k.S[tag][o1:]
m,o1=recs(k.S[b'TAPR'],0,'<iBBBBffff'); u,o2=recs(t.S[b'TAPR'],0,'<iBBBBffff'); K,Bk=mix('TAPR',m,u,lambda r:r[0] in gone); m2,p1=recs(k.S[b'TAPR'],o1,'<iffff'); u2,p2=recs(t.S[b'TAPR'],o2,'<iffff'); K2,B2=mix('TAPR offsets',m2,u2,lambda r:r[0] in gone)
k.S[b'TAPR']=P_('<iBBBBffff',order(m,K,Bk,0))+P_('<iffff',order(m2,K2,B2,0))+k.S[b'TAPR'][p1:]
f='<iiffB'; m,o1=recs(k.S[b'XING'],0,f); u,o2=recs(t.S[b'XING'],0,f); K,Bk=mix('XING',m,u,lambda r:r[0] in gone and r[1] in gone); k.S[b'XING']=P_(f,K+Bk)+k.S[b'XING'][o1:]
f='<iiiifff'; m,o1=recs(k.S[b'SPLT'],0,f); u,o2=recs(t.S[b'SPLT'],0,f); print('SPLT same as today',m==u)
def routes(b):
    n,=struct.unpack_from('<i',b,0); p=4; o=[]
    for _ in range(n):
        q=p
        for _ in range(2): p+=1+b[p]
        nm=b[q+1:q+1+b[q]].decode(); p+=2+4+1+12; m,=struct.unpack_from('<i',b,p); p+=4; o.append((nm,b[q:p+5*m],[struct.unpack_from('<i',b,p+5*i)[0] for i in range(m)])); p+=5*m
    assert p==len(b); return o
rm,rt=routes(k.S[b'ROUT']),routes(t.S[b'ROUT']); o=[]
for (n,b,E),(n0,b0,E0) in zip(rm,rt):
    assert n==n0; todays=all(e in off for e in E0); print('route',n,'%d pieces'%len(E0),'today\'s' if todays else 'mine, %d of its pieces off the tiles, %s today'%(sum(e in off for e in E),'the same as' if b==b0 else 'differs from')); o.append(b0 if todays else b)
k.S[b'ROUT']=struct.pack('<i',len(o))+b''.join(o)
# the seven new pieces of other places: back halves of quiet streets
busy=set()
for tag,fmt,ei in((b'SPAN','<iff',0),(b'TAGN','<IIIBfif',5),(b'CULV','<Iififff',3),(b'LENT','<ifbf',0),(b'BRST','<iI',0),(b'ADVS','<iB',0)): busy|={r[ei] for r in recs(k.S[tag],0,fmt)[0]}
busy|={r[0] for r in recs(k.S[b'TAPR'],0,'<iBBBBffff')[0]}|{q for r in recs(k.S[b'XING'],0,'<iiffB')[0] for q in r[:2]}|{q for r in m for q in r[1:4]}
def med(b): n,=struct.unpack_from('<i',b,12); p=16; o={}; 
def medians(b):
    n,=struct.unpack_from('<i',b,12); p=16; o={}
    for _ in range(n): e,m=struct.unpack_from('<iH',b,p); p+=6; o[e]=b[p:p+7*m]; p+=7*m
    return o
MM=medians(k.rd(F.R+'charlotte_medianplan.bytes')); MT=medians(open(LAB+'medianplan.bytes','rb').read()); busy|=set(MM)|set(MT)
arms={}
for f in('mouths','crosswalks'):
    for nm,b in(('new',k.rd(F.R+'charlotte_%s.bytes'%f)),('today',open(LAB+f+'.bytes','rb').read())): n,=struct.unpack_from('<i',b,12); arms[f,nm]=(b[:12],[bytes(b[16+9*i:25+9*i]) for i in range(n)]); assert len(b)==16+9*n; busy|={struct.unpack_from('<i',r,0)[0]>>1 for r in arms[f,nm][1]}
allr=[LineString(np.vstack([k.P[e] for e in E])) for _,_,E in rm]; lapc=np.mean([k.P[e].mean(0) for e in range(25581,len(k.E))],0); C=[]
for e in sorted(off):
    r=k.E[e]; L=F.cum(k.P[e])[-1]
    if e in busy or e in BACK or r[4]!=0 or not 160<L<260 or r[6]!=0 or (e in k.H and k.H[e][1]) or r[5]!=2: continue
    if any(len(at_[q])!=3 for q in r[:2]) or np.hypot(*(k.P[e].mean(0)-lapc))<4000: continue
    p=Point(k.P[e].mean(0)); 
    if min(p.distance(q) for q in allr)<1500: continue
    C.append(e)
print(len(C),'quiet streets to choose from'); pick=C[::max(1,len(C)//len(DEAD))][:len(DEAD)]; assert len(pick)==len(DEAD)
for i,(f,e) in enumerate(zip(DEAD,pick)):
    n,g=k.split(e,round(F.cum(k.P[e])[-1]/2,2)); k.LS[g]=k.LS[e]
    k.E[f],k.P[f],k.LS[f],k.walk[f],k.strip[f]=k.E.pop(),k.P.pop(),k.LS.pop(),k.walk.pop(),k.strip.pop(); k.H[f]=k.H.pop(g) if g in k.H else None
    if k.H[f] is None: k.H.pop(f)
    for q in k.lane: k.lane[q][0][f]=k.lane[q][0].pop()
    if i<len(DN): k.N[DN[i]]=k.N.pop(); k.E[e][1]=DN[i]; k.E[f][0]=DN[i]
    a,s,_,L=k.cuts[-1]; k.cuts[-1]=(a,s,f,L); print('piece',f,'= back half of',e,k.names[k.E[e][2]],'(%.0f,%.0f), %.0f m'%(*k.P[f][0],L),'node',k.E[f][0])
assert len(k.E)==25626 and len(k.lane['laneplan'][0])==25626
if os.path.exists(B): sys.exit('there is a folder '+B)
shutil.copytree(A,B); k.save(B)
# plans by arm and by piece
for f in('mouths','crosswalks'):
    h,m=arms[f,'new']; _,u=arms[f,'today']; key=lambda r:struct.unpack_from('<i',r,0)[0]>>1 in gone; K,Bk=mix(f,m,u,key); R=sorted(K+Bk,key=lambda r:struct.unpack_from('<i',r,0)[0]) if [struct.unpack_from('<i',r,0)[0] for r in m]==sorted(struct.unpack_from('<i',r,0)[0] for r in m) else K+Bk; open(B+'/'+F.R+'charlotte_%s.bytes'%f,'wb').write(h[:8]+struct.pack('<ii',25626,len(R))+b''.join(R))
O={e:v for e,v in MM.items() if e not in gone}; O.update({e:v for e,v in MT.items() if e in gone}); b=k.rd(F.R+'charlotte_medianplan.bytes'); open(B+'/'+F.R+'charlotte_medianplan.bytes','wb').write(b[:8]+struct.pack('<ii',25626,len(O))+b''.join(struct.pack('<iH',e,len(O[e])//7)+O[e] for e in sorted(O))); print('median plan',len(MM),'->',len(O),'pieces')
b=k.rd(F.R+'charlotte_noturn.bytes'); n,=struct.unpack_from('<i',b,8); R=[struct.unpack_from('<iii',b,12+12*i) for i in range(n)]; K=[r for r in R if (int(k.N[r[0]][0]//256),int(k.N[r[0]][1]//256)) in tl]; print('forbidden turns',n,'->',len(K),R); open(B+'/'+F.R+'charlotte_noturn.bytes','wb').write(b[:8]+struct.pack('<i',len(K))+b''.join(struct.pack('<iii',*r) for r in K))
# the patch rows of the crossings: the game's own file (one row of Chantilly had been dropped with another round), only the counts are ours; and nothing behind the lane plans may name the seven moved pieces
b=open('C:/Users/mcgee/PSXLab/CityPlan/charlotte_patchplan.bytes','rb').read(); assert b[:4]==b'PPLN'; open(B+'/'+F.C+'charlotte_patchplan.bytes','wb').write(b[:8]+struct.pack('<ii',len(k.E),len(k.N))+b[16:])
import subprocess
for q in k.lane: subprocess.run([sys.executable,'uc/droptrns.py',B+'/'+F.R+'charlotte_'+q+'.bytes',*map(str,DEAD)],check=True)
json.dump({'back':relen,'pick':pick},open(B+'/offtoday.json','w'))
