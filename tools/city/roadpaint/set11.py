# set11.py OUTPLAN OUTTSV : lane sets for the pieces of the ten trial streets from the readings by eye (rd10_all.tsv). One-way pieces: every lane of the piece is a column,
# a lane may be missing at the start and at the end; bays that do not fit that stay as they are and are listed. Widths, S, left and right are not touched (lanefit.py lays them).
import sys; OA=sys.argv[1:3]; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
import re,json
FAM=[[5,6,7,8,21],[9,10,11],[None,12,13,14,22],[None,15,16,17,18,19]]
def prof(p0,n):
    for f in FAM:
        if p0 in f and n-1<len(f) and f[n-1] is not None: return f[n-1]
    return FAM[0][n-1] if n<=5 else None
hands=set(int(x) for x in re.findall(r'^\s*(\d+)',open('C:/Users/mcgee/PSXWork/batch1/from_lanes/hands_off.txt').read(),re.M))
NOV={9712,9713,9714,3166,3167,3182,10103,3187,284,1464,10102,9393,6287,6286,10118,6288}   # University City x W.T. Harris, measured by hand in November: the program does not read the plan there
hands|=NOV
HOLD=set(json.load(open('tmp/hold.json'))) if __name__=='__main__' and len(sys.argv)<2 and __import__('os').environ.get('HOLD') else set()   # two readers differ: today's lanes
KEEP={10453:"three through lanes as today; exit and entrance lane at the ends belong to the ramps",13877:"three through lanes as today; exit and entrance lane at the ends belong to the ramps",1137:"38 m under a bridge, five lanes on the photo, neighbors not read yet"}
def ccount(x):
    t=[z for z in x.split() if z.startswith('>')]
    ll=0
    for z in t:
        if z=='>l': ll+=1
        else: break
    r=0
    for z in reversed(t):
        if z=='>r': r+=1
        else: break
    return ll,len(t)-ll-r,r
def segs(i):
    L=cum(c.P[i])[-1]; o=[]
    for a,b,x,g,n,f in merge(i):
        if x=='J' or '?' in x or '<' in x: continue
        q=ccount(x); o.append([a,b,q[0],q[1],q[2],n,g])
    return L,o
def cols(o):
    """columns lo..hi of every stretch: what is new or gone on the left counts by the left bays, the rest on the right unless the note says left"""
    lo,hi=0,sum(o[0][2:5])-1; C=[(lo,hi)]
    for p,q in zip(o,o[1:]):
        t0,t1=sum(p[2:5]),sum(q[2:5]); dl=q[2]-p[2]; dr=q[4]-p[4]; dn=q[3]-p[3]; nt=(p[5]+' '+q[5]).lower()
        L_,R_=dl,dr
        if dn:
            if dl and dl==-dn: L_=0                          # a through lane becomes a turn lane (or back): no new column
            elif dr and dr==-dn: R_=0
            elif dl*dn<0 and abs(dn)<abs(dl): L_=dl+dn
            elif dr*dn<0 and abs(dn)<abs(dr): R_=dr+dn
            elif 'left lane end' in nt or 'joins from the left' in nt or 'closed lane' in nt: L_=dl+dn
            else: R_=dr+dn
        lo-=L_; hi+=R_; C.append((lo,hi))
    return C
def envelope(m,o):
    """m: lanes missing per stretch. Returns the best one that falls and then rises again, and the stretches it had to give up"""
    best=None
    for p in range(len(m)):
        if m[p]!=0: continue
        w=list(m)
        for q in range(p-1,-1,-1): w[q]=max(w[q],w[q+1])
        for q in range(p+1,len(m)): w[q]=max(w[q],w[q-1])
        # a bay at the junction ahead weighs double
        lost=sum((o[q][1]-o[q][0])*(w[q]-m[q])*(2 if q==len(m)-1 else 1) for q in range(len(m)))
        if best is None or lost<best[0]: best=(lost,w,p)
    return best
def make(i):
    L,o=segs(i)
    if i in hands: return 'hand',None
    if not o: return 'no reading',None
    un=[(a,b) for a,b,x,*_ in merge(i) if '?' in x]
    J=[(a,b) for a,b,x,*_ in merge(i) if x=='J']
    C=cols(o); mn=min(a for a,b in C); mx=max(b for a,b in C)
    ml=[a-mn for a,b in C]; mr=[mx-b for a,b in C]; N=mx-mn+1
    # where the count changes inside a stretch nobody read, the place is not known
    for q in range(len(o)-1):
        if o[q+1][0]-o[q][1]>30 and C[q]!=C[q+1] and not any(a<o[q+1][0] and b>o[q][1] for a,b in J): return 'place of the change not read',None
    endJ=max([b for a,b in J],default=0); last=max(o[-1][1],endJ)
    if last<L-45: return 'end not read',(N,ml,mr)
    first=min([o[0][0]]+[a for a,b in J])
    if first>45: return 'start not read',(N,ml,mr)
    el,er=envelope(ml,o),envelope(mr,o); rows=[]; lost=[]; F=0; nmis=[[0,0],[0,0]]
    # more lanes than any street profile has: the shorter outermost turn lane is left out
    while N>5:
        ln=[sum(o[q][1]-o[q][0] for q in range(len(o)) if w[q]==0) for w in(el[1],er[1])]; can=[max(z[t] for z in o)>0 and max(m)>0 for t,m in((2,ml),(4,mr))]
        if not any(can): return 'more than five lanes',(N,ml,mr)
        sd=0 if can[0] and (not can[1] or ln[0]<=ln[1]) else 1; m=ml if sd==0 else mr
        for q in range(len(o)):
            if m[q]==0: lost.append((sd,round(o[q][0]),round(o[q][1]),1)); o[q][2 if sd==0 else 4]-=1
        m=[max(0,z-1) for z in m]; N-=1
        if sd==0: ml=m; mn+=1; C=[(max(a,mn),b) for a,b in C]
        else: mr=m; mx-=1; C=[(a,min(b,mx)) for a,b in C]
        el,er=envelope(ml,o),envelope(mr,o)
    for sd,(cost,w,p),m in((0,el,ml),(1,er,mr)):
        for q in range(len(o)):
            if w[q]>m[q]: lost.append((sd,round(o[q][0]),round(o[q][1]),w[q]-m[q]))
        for k in range(1,max(w)+1):
            a=[q for q in range(p) if w[q]>=k]
            if a:
                q=a[-1]; full=o[q+1][0]; tp=0.
                if 'open' in o[q][5]: tp=o[q][1]-o[q][0]
                if full-o[q][1]>8: full=o[q+1][0]
                if full>10: rows.append((0,sd,10+k,1.,round(full,1))); rows.append((0,2,10,0.,round(min(max(8.,tp or 15.),full),1))); nmis[sd][0]=max(nmis[sd][0],k)
            b=[q for q in range(p+1,len(o)) if w[q]>=k]
            if b:
                q=b[0]-1; e_=o[q][1]; merging=any(z in o[q][5]+o[b[0]][5] for z in('lane end','merge')); tp=25. if merging else 8.
                if merging: e_=min(L-6,e_+15)
                if L-e_+(tp if merging else 0)>10: rows.append((1,sd,10+k,1.,round(L-e_+(tp if merging else 0),1))); rows.append((1,2,10,0.,tp)); nmis[sd][1]=max(nmis[sd][1],k)
        # turn lanes
        t=2 if sd==0 else 4
        if o[-1][1]>L-60 or endJ>L-60:
            for z in range(o[-1][t]):
                col=(C[-1][0]+z if sd==0 else C[-1][1]-z)-mn
                if (sd==0 and z>=w[-1]-m[-1]) or (sd==1 and z>=w[-1]-m[-1]): F|=1<<col
        # a bay that ends inside the piece
        if o[-1][t]==0 and w[p]==0 and o[p][t]>0:
            q=p
            while q>0 and o[q-1][t]>0 and w[q-1]==0: q-=1
            z=p
            while z+1<len(o) and o[z+1][t]>0 and w[z+1]==0: z+=1
            if o[z][1]-o[q][0]>9: rows.append((0,sd,1,round(o[q][0],1),round(o[z][1],1)))
        elif o[-1][t]>0:
            q=len(o)-1
            while q>0 and o[q-1][t]>0 and w[q-1]<=w[-1]: q-=1
            rows.append((0,sd,0,0.,round(max(6.,L-o[q][0]-(4 if o[q][0]>14 else 0)),1)))
    rows=list(dict.fromkeys(rows))
    # one opening length per end: the longest
    tpr={}
    for r in rows:
        if r[2]==10: tpr[r[0]]=max(tpr.get(r[0],0.),r[4])
    rows=[r for r in rows if r[2]!=10]+[(k,2,10,0.,v) for k,v in tpr.items()]
    for en in(0,1):
        if not any(r[0]==en and r[2]>10 for r in rows): rows.append((en,2,2,0.,0.))
    return 'ok',dict(L=L,N=N,F=F,rows=rows,lost=lost,o=o,C=C,miss=nmis)
if __name__=='__main__':
    Rn=list(Rr); CT=collections.Counter(); KM=collections.Counter(); table=[]; done=[]; sk=collections.defaultdict(list)
    for i in sorted(R):
        e=c.E[i]
        if not e['oneway']: continue
        if i in KEEP: p,st=game(i); table.append((i,e['name'],cum(c.P[i])[-1],PR[p][2],'','today' if i!=1137 else 'stay',KEEP[i],None)); continue
        if i in HOLD: p,st=game(i); table.append((i,e['name'],cum(c.P[i])[-1],PR[p][2],'','stay','held: my count and the machine differ, waits for the third reader',None)); continue
        k,d=make(i); p,st=game(i); N0=PR[p][2]; Lp=cum(c.P[i])[-1]; miss0=[r for r in TR.get(i,[]) if 11<=r[2]<=15]
        if k!='ok':
            _,o=segs(i); same=bool(o) and all(sum(q[2:5])==N0 for q in o) and not miss0
            KK='as built, '+k if same else k; CT[KK]+=1; KM[KK]+=Lp; sk[KK].append(i); table.append((i,e['name'],Lp,N0,'','stay' if not same else 'today',k,None)); continue
        fs=tuple(st) if st else (N0,0,0,0,0); w=(d['N'],0,0,d['F'],0)
        simple=not any(11<=r[2]<=15 for r in d['rows'])
        if d['N']==N0 and simple and not miss0 and (d['F']==fs[3] or (d['F']==0 and fs[3]==0)): KK='as built'; table.append((i,e['name'],Lp,N0,N0,'today','',d)); CT[KK]+=1; KM[KK]+=Lp; continue
        pn=prof(e['prof'],d['N'])
        if pn is None: sk['no profile for %d lanes'%d['N']].append(i); table.append((i,e['name'],Lp,N0,d['N'],'stay','no profile for that many lanes',d)); CT['no profile']+=1; continue
        KK='same count, turn lanes' if d['N']==N0 and simple else 'new set'; CT[KK]+=1; KM[KK]+=Lp
        r=l.r[i]; h=l.hdr(i) if r and len(r)>=3 else 3; o32=r[h-2:h] if r and r[2]&32 else b''; frm=r[0] if r and r[0]!=255 else e['prof']
        l.r[i]=bytes([frm,pn if pn!=frm else 255,(r[2] if r else 0)|8])+bytes(w)+o32+(r[h:] if r else b'')
        Rn=[q for q in Rn if not(q[0]==i and q[3] in(0,1,2,10,11,12,13,14,15))]+[(i,)+q for q in d['rows']]
        done.append(i); table.append((i,e['name'],Lp,N0,d['N'],'apply',KK,d))
    # two-way pieces, set by hand from the same readings: [lanes a->b, lanes b->a, centre, turn-only a->b, turn-only b->a], rows
    FULL=[(0,2,2,0.,0.),(1,2,2,0.,0.)]
    TW={7836:((4,2,1,1,0),FULL),7835:((3,2,3,0,0),FULL),17051:((3,2,3,0,0),FULL),5744:((2,2,3,0,0),FULL),4905:((2,3,1,0,0),FULL),15421:((4,2,1,1,0),FULL),16668:((2,3,1,0,1),FULL),
        1460:((3,3,1,4,1),[(0,1,11,1.,85.),(0,2,10,0.,25.),(1,0,11,1.,89.),(1,2,10,0.,25.)]),2095:((2,3,1,0,1),[(1,0,11,1.,681.),(1,2,10,0.,25.),(0,2,2,0.,0.)]),5911:((2,2,1,0,0),FULL),11162:((2,2,1,0,0),FULL),7408:((2,1,1,1,0),FULL),15428:((2,3,1,0,6),FULL),8155:((4,2,1,12,0),FULL),16875:((3,2,1,1,0),FULL),854:((1,1,2,0,0),[(0,2,11,1.,195.),(0,2,10,0.,30.),(1,2,2,0.,0.)])}
    TWP={2:0,3:1,4:2,5:3,6:4}
    for i,(w,rw) in TW.items():
        e=c.E[i]; n=w[0]+w[1]+(w[2]>=2); p,st=game(i); assert not e['oneway']; pn=TWP[n]; r=l.r[i]; h=l.hdr(i) if r and len(r)>=3 else 3; o32=r[h-2:h] if r and r[2]&32 else b''; frm=r[0] if r and r[0]!=255 else e['prof']
        l.r[i]=bytes([frm,pn if pn!=frm else 255,(r[2] if r else 0)|8])+bytes(w)+o32+(r[h:] if r else b'')
        Rn=[q for q in Rn if not(q[0]==i and q[3] in(0,1,2,4,10,11,12,13,14,15))]+[(i,)+q for q in rw]; done.append(i); Lp=cum(c.P[i])[-1]
        table.append((i,e['name'],Lp,PR[p][2],n,'apply','two-way, set by hand '+str(list(w)),None))
    for i in(701,1764,3814,6093,7326,7805,10493,13706,16672,18845,13652):
        if i in R: table.append((i,c.E[i]['name'],cum(c.P[i])[-1],PR[game(i)[0]][2],'','today','two-way, the photo has the lanes of today',None))
    _,rest=rules(l); l.t=b'TRNS'+struct.pack('<i',len(Rn))+b''.join(struct.pack('<iBBBff',*q) for q in Rn)+rest; l.write(OA[0])
    for k,v in CT.most_common(): print('%-46s %4d pieces %.1f km %s'%(k,v,KM[k]/1000,sk.get(k,[])[:10]))
    with open(OA[1],'w',encoding='utf-8',newline='\n') as f:
        f.write('piece\tstreet\tlength_m\tlanes_today\tlanes_new\tdo\twhy\tmissing at start (left right)\tmissing at end (left right)\tturn lanes\tbays not in the set (side s0-s1)\n')
        for i,n,Lp,N0,N1,do,why,d in table:
            f.write('\t'.join(map(str,(i,n,round(Lp),N0,N1,do,why)+((('%d %d'%(d['miss'][0][0],d['miss'][1][0]),'%d %d'%(d['miss'][0][1],d['miss'][1][1]),bin(d['F'])[2:],' '.join('%s %d-%d'%('LR'[z[0]],z[1],z[2]) for z in d['lost']))) if d else ('','','',''))))+'\n')
    json.dump(done,open('tmp/set11_ids.json','w')); print('bays not in a set:',sum(len(t[7]['lost']) for t in table if t[7] and t[5]=='apply'))
