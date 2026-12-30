# set12.py OUTPLAN OUTTSV : set11.py with kind 28 (12-29): every bay of a piece has its start and its end, as many a side as the photo shows; nothing is given up but a sixth lane. HOLD=1: pieces of tmp/hold.json keep today's lanes,
# and a new piece beside one that waits keeps them too where a lane that goes on in the photo would break off at their joint (tmp/hold_joint.json)
import sys,os; AR=sys.argv[1:3]; sys.argv=['x']+(AR or ['tmp/x.bytes','tmp/x.tsv']); src=open('set11.py').read().split("\nif __name__=='__main__':"); MAIN=__name__=='__main__'
exec(src[0]); hands-={int(z) for z in os.environ.get('LIFT','').split()}; HOLD=set(json.load(open('tmp/hold.json'))) if os.environ.get('HOLD') else set(); HOLD={int(z) for z in HOLD}
VIRT={}   # what a joint shows for certain about this piece: {(piece, 0 start | 1 end): (left, through, right lanes there)}; a lane that is full where the next piece starts has opened before the joint, one that is still there at the joint closes behind it
OPENE=set()   # (piece, end): a ramp brings a lane or takes it along there, every lane is full right up to the joint
# lanes of the photo that are a ramp of their own in the street file (it joins or leaves some meters beside the photo's place): not in the street's set
LINKLANE={7398:'slip road 7689 leaves at the start',1139:'ramp 277 joins at 182, on the photo at 142',18898:'ramp 278 joins at 110, on the photo at 80'}
segs0=segs
def segs(i):
    L,o=segs0(i)
    if i in LINKLANE and len(o)>1:
        q=0 if 'start' in LINKLANE[i] else len(o)-1; z=o[1 if q==0 else q-1]
        if sum(o[q][2:5])>sum(z[2:5]): o[q][2:5]=z[2:5]
    if o and (i,0) in VIRT and o[0][0]<14: o=[[0.,2.]+list(VIRT[i,0])+['virt','']]+o; o[1][0]=max(o[1][0],2.)
    if o and (i,1) in VIRT and o[-1][1]>L-14: o=o+[[L-2.,L]+list(VIRT[i,1])+['virt','']]; o[-2][1]=min(o[-2][1],L-2.)
    return L,o
TAP=15.; EXTRA=collections.defaultdict(list)   # rows a joint asks for: piece -> [(side, lanes, a0, a1)]
def make(i):
    L,o=segs(i)
    if i in hands: return 'hand',None
    if not o: return 'no reading',None
    un=[(a,b) for a,b,x,*_ in merge(i) if '?' in x]; J=[(a,b) for a,b,x,*_ in merge(i) if x=='J']
    C=cols(o); mn=min(a for a,b in C); mx=max(b for a,b in C); ml=[a-mn for a,b in C]; mr=[mx-b for a,b in C]; N=mx-mn+1
    for q in range(len(o)-1):
        if o[q+1][0]-o[q][1]>30 and C[q]!=C[q+1] and not any(a<o[q+1][0] and b>o[q][1] for a,b in J): return 'place of the change not read',None
    endJ=max([b for a,b in J],default=0); last=max(o[-1][1],endJ)
    if last<L-45: return 'end not read',(N,ml,mr)
    first=min([o[0][0]]+[a for a,b in J])
    if first>45: return 'start not read',(N,ml,mr)
    rows=[]; lost=[]; F=0
    while N>5:   # more lanes than any street profile has: the outermost turn lane that is there over the shorter length is left out
        ln=[sum(o[q][1]-o[q][0] for q in range(len(o)) if w[q]==0) for w in(ml,mr)]; can=[max(z[t] for z in o)>0 and max(m)>0 for t,m in((2,ml),(4,mr))]
        if not any(can): return 'more than five lanes',(N,ml,mr)
        sd=0 if can[0] and (not can[1] or ln[0]<=ln[1]) else 1; m=ml if sd==0 else mr
        for q in range(len(o)):
            if m[q]==0: lost.append((sd,round(o[q][0]),round(o[q][1]),1)); o[q][2 if sd==0 else 4]-=1
        m=[max(0,z-1) for z in m]; N-=1
        if sd==0: ml=m; mn+=1; C=[(max(a,mn),b) for a,b in C]
        else: mr=m; mx-=1; C=[(a,min(b,mx)) for a,b in C]
    shut=[]; opn=[]; mer=False
    for sd,m in((0,ml),(1,mr)):
        for k in range(1,max(m)+1):
            A=0. if m[0]>=k else None
            for q in range(len(o)):
                sh=m[q]>=k; nx=m[q+1]>=k if q+1<len(o) else None
                if sh and nx is False:
                    B=o[q+1][0]
                    if B-A>5: shut.append((sd,k,A,B))
                    if 'open' in o[q][5]: opn.append(o[q][1]-o[q][0])
                    A=None
                elif not sh and nx: A=o[q][1]; mer|=any(z in o[q][5]+o[q+1][5] for z in('lane end','merge'))
            if A is not None and m[-1]>=k and L-A>5: shut.append((sd,k,A,L))
    # what a joint asks for, on top: the lanes that begin or end there
    for sd,k,a0,a1 in EXTRA.get(i,()):
        base=(ml if sd==0 else mr)[0 if a0<1 else -1]
        if base+k<N: shut.append((sd,base+k,a0,a1))
    # two rows of the same side and number that touch are one
    S_=[]
    for z in sorted(set(shut)):
        if S_ and S_[-1][:2]==z[:2] and z[2]<=S_[-1][3]+3: S_[-1]=S_[-1][:3]+(max(z[3],S_[-1][3]),)
        else: S_.append(z)
    shut=S_; tO=round(min(30.,max(10.,float(np.mean(opn)))),1) if opn else TAP; tC=25. if mer else TAP
    # the reading names the place where a lane is 2.7 m wide: two thirds up the taper's curve. The row ends (begins) where it is full, a third of the taper behind (before) it
    nxt=lambda s:next((z[1] for z in o if abs(z[0]-s)<.6),L); prv=lambda s:next((z[0] for z in o if abs(z[1]-s)<.6),0.)
    shut=[(sd,k,a0 if a0<2.6 else max(a0-tC/3,min(a0,prv(a0)+4)),a1 if a1>L-2.6 else min(a1+tO/3,max(a1,nxt(a1)-4))) for sd,k,a0,a1 in shut]
    rows+=[(k,sd,28,round(a0,1),round(a1,1)) for sd,k,a0,a1 in shut]
    if opn: rows.append((0,2,10,0.,tO))
    if mer: rows.append((1,2,10,0.,tC))
    for sd,t in((0,2),(1,4)):
        end=o[-1][1]>L-60 or endJ>L-60; nr=len(o)-(o[-1][5]=='virt'); q=nr-1; z0=nr
        if o[-1][5]=='virt' and o[-1][t]>o[nr-1][t]:      # the bay of the next piece that opens here already: a turn lane too, its line is dotted
            for z in range(o[-1][t]): F|=1<<((C[-1][0]+z if sd==0 else C[-1][1]-z)-mn)
        if end and o[q][t]>0:
            for z in range(o[q][t]): F|=1<<((C[q][0]+z if sd==0 else C[q][1]-z)-mn)
            while q>0 and o[q-1][t]>0 and o[q-1][5]!='virt': q-=1
            z0=q; rows.append((0,sd,0,0.,round(max(6.,L-o[q][0]-(4 if o[q][0]>14 else 0)),1)))
        q=int(o[0][5]=='virt')
        while q<z0:      # bays that end inside the piece: solid line and arrows
            if o[q][t]>0:
                z=q
                while z+1<z0 and o[z+1][t]>0: z+=1
                out=all((C[y][0]==mn if sd==0 else C[y][1]==mx) for y in range(q,z+1))
                if o[z][1]-o[q][0]>9 and out: rows.append((0,sd,1,round(o[q][0],1),round(o[z][1],1)))
                q=z
            q+=1
    rows+=[(0,0,28,0. if en==0 else round(L,1),0. if en==0 else round(L,1)) for en in(0,1) if (i,en) in OPENE and not any(z[2]<1 if en==0 else z[3]>L-1 for z in shut)]
    rows=list(dict.fromkeys(rows))
    for en in(0,1):
        if not any(r[2]==28 and (r[3]<1 if en==0 else r[4]>L-1) for r in rows): rows.append((en,2,2,0.,0.))
    at=lambda sd,en:max([k for s,k,a0,a1 in shut if s==sd and (a0<1 if en==0 else a1>L-1)],default=0)
    return 'ok',dict(L=L,N=N,F=F,rows=rows,lost=lost,o=o,C=C,miss=[[at(0,0),at(0,1)],[at(1,0),at(1,1)]])
# ---- the joints of two pieces ----
IN=collections.defaultdict(list); OUT=collections.defaultdict(list); DEG=collections.Counter()
for i,e in enumerate(c.E):
    DEG[e['a']]+=1; DEG[e['b']]+=1
    if e['oneway']: IN[e['b']].append(i); OUT[e['a']].append(i)
def today_open(i,en):   # lanes of today's set that are there at an end
    p,st=game(i); return PR[p][2]-sum(max([r[2]-10 for r in TR.get(i,[]) if 11<=r[2]<=15 and r[0]==en and r[1]==sd],default=0) for sd in(0,1))
def joints(hold):
    """new holds where a lane that goes on would break off beside a piece that waits; EXTRA rows where lanes begin or end at a joint"""
    EXTRA.clear(); VIRT.clear(); OPENE.clear(); more={}; J2=[(IN[x][0],OUT[x][0]) for x in IN if DEG[x]==2 and len(IN[x])==1 and len(OUT[x])==1]
    new=lambda i:i in R and i not in hold and i not in KEEP and i not in hands and make(i)[0]=='ok'
    v={}
    for i,j in J2:
        ni,nj=new(i),new(j)
        if not(ni and nj): continue
        (Li,oi),(Lj,oj)=segs(i),segs(j); a,b=oi[-1],oj[0]
        if a[1]<Li-14 or b[0]>14: continue
        (l0,h0),(l1,h1)=cols([a,b]); w=list(a[2:5]); u=list(b[2:5])
        for sd,d in((0,l0-l1),(1,h1-h0)):
            t=2 if sd==0 else 4
            if d>0: k=min(d,b[t]); w[0 if sd==0 else 2]+=k; w[1]+=d-k           # the next piece starts with the lane: it opens in this one
            if d<0 and a[t]<-d+(b[t] if a[t]>=b[t] else 0): u[1]+=-d             # a through lane is still there at the joint: it closes in the next one (a turn lane ends at its opening, as before)
        if w!=list(a[2:5]) and sum(w)<=5: v[i,1]=tuple(w)
        if u!=list(b[2:5]) and sum(u)<=5: v[j,0]=tuple(u)
    VIRT.update(v)
    for x in set(IN)&set(OUT):
        m=[i for i in IN[x] if not c.E[i]['link']]; q=[j for j in OUT[x] if not c.E[j]['link']]; li=[i for i in IN[x] if c.E[i]['link']]; lo_=[j for j in OUT[x] if c.E[j]['link']]
        if len(m)!=1 or len(q)!=1 or DEG[x]!=2+len(li)+len(lo_) or len(li)+len(lo_)!=1: continue
        i,j=m[0],q[0]; ni,nj=new(i),new(j)
        if not(ni and nj): continue
        (Li,oi),(Lj,oj)=segs(i),segs(j)
        if oi[-1][1]<Li-14 or oj[0][0]>14: continue
        ra,rb=sum(oi[-1][2:5]),sum(oj[0][2:5])
        if li and rb>ra: OPENE.add((j,0))
        if lo_ and ra>rb: OPENE.add((i,1))
    for i,j in J2:
        ni,nj=new(i),new(j)
        if not(ni or nj): continue
        Li,oi=segs(i) if i in R else (0,[]); Lj,oj=segs(j) if j in R else (0,[])
        a=oi[-1] if oi and oi[-1][1]>Li-14 else None; b=oj[0] if oj and oj[0][0]<14 else None
        ra,rb=(sum(a[2:5]) if a else None),(sum(b[2:5]) if b else None)
        ca=ra if ni else today_open(i,1); cb=rb if nj else today_open(j,0)
        if ra and rb and ca is not None and cb is not None and min(ca,cb)<min(ra,rb):
            if ni and not nj: more[i]='lane breaks off at the joint with %d, which has the lanes of today'%j
            if nj and not ni: more[j]='lane breaks off at the joint with %d, which has the lanes of today'%i
            continue
        if ra and rb and ca==ra and cb==rb:
            (l0,h0),(l1,h1)=cols([a,b]); 
            for sd,d in((0,l0-l1),(1,h1-h0)):
                if d>0 and nj: EXTRA[j].append((sd,d,0.,min(TAP,.6*Lj)))
                if d<0 and ni: EXTRA[i].append((sd,-d,Li-min(TAP,.6*Li),Li))
    return more
if MAIN:
    HJ={}
    while True:
        m=joints(set(HOLD)|set(HJ)); m={k:v for k,v in m.items() if k not in HJ}
        if not m or not os.environ.get('HOLD'): break
        HJ.update(m)
    HOLD|=set(HJ); json.dump({str(k):v for k,v in HJ.items()},open('tmp/hold_joint.json','w')); print('kept as today for a joint:',len(HJ),'pieces; rows a joint asks for on',len(EXTRA),'pieces; lanes that open before or close behind a joint:',len(VIRT),'; ends open to a ramp:',len(OPENE))
    t=src[1].replace("11<=r[2]<=15 for r in d['rows']","(11<=r[2]<=15 or r[2]==28) for r in d['rows']").replace("q[3] in(0,1,2,10,11,12,13,14,15)","q[3] in(0,1,2,10,11,12,13,14,15,28)")
    assert t.count('28')>=2; OA=AR; __name__='__main__'; exec('if 1:'+t)
