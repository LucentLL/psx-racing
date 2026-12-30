# streetnum.py WAYS PLAN "STREET" OUT [answers.txt ...] : the lanes the cars have against the lanes on the photo, every meter of the WHOLE street, both directions on two-way pieces.
# First line: how much of the street was judged. Stops when a piece of the street is missing in the dump. Four numbers: read by two | read by one | not read | right of what is read. With answers files: the second reading, and where the two differ.
import sys,os,glob,collections,csv
def load(paths,prio=True):
    R=collections.defaultdict(list)
    for f in paths:
        for l in open(f,encoding='utf-8'):
            q=l.rstrip('\n').split('|')
            if len(q)>=5 and q[0].strip().isdigit(): R[int(q[0])].append((float(q[1]),float(q[2]),q[3].strip(),q[4].strip(),os.path.basename(f)[:-4],q[5].strip() if len(q)>5 else ''))
    return R
def cnt(t,ch):
    z=[w for w in t if w.startswith(ch)]; return (sum(w==ch+'l' for w in z),sum(w not in(ch+'l',ch+'r') for w in z),sum(w==ch+'r' for w in z))
def mine(c,ids):   # first reading, per meter: {piece: [ (forward, back, grade) ]}; 'X' = inside a crossing, None = not read
    R=load(sorted(glob.glob('rd10/*.txt'))); O={}
    for i in ids:
        L=c.L[i]; n=max(1,int(round(L))); v=[[None,None,''] for _ in range(n)]; ow=c.E[i]['oneway']
        for a,b,x,g,f,nt in sorted(R[i],key=lambda r:(r[4]!='third',r[4]!='ownr',r[3]=='U')):
            if '?' in x: continue
            own=x.split('##')[0].split() if ow else x.replace('##',' ').split()
            fw,bk=('X','X') if x=='J' else (cnt(own,'>'),None if ow else cnt(own,'<'))
            if fw!='X' and not ow and sum(bk)==0: bk=None
            if fw!='X' and not ow and sum(fw)==0: fw=None
            for m in range(n):
                if a-.6<=m+.5<=b+.6 or (b>L-1.5 and m+.5>=a):
                    if v[m][0] is None and fw is not None: v[m][0]=fw; v[m][2]=g
                    if v[m][1] is None and bk is not None: v[m][1]=bk
        O[i]=v
    return O
def second(c,ids,files):   # piece|from|to|L T R|L T R or -|sure|remark
    O={i:[[None,None,''] for _ in range(max(1,int(round(c.L[i]))))] for i in ids}; bad=[]
    for f in files:
        for l in open(f,encoding='utf-8-sig'):
            q=[z.strip() for z in l.rstrip('\n').split('|')]
            if len(q)<6 or not q[0].isdigit(): continue
            i=int(q[0]); 
            if i not in O: bad.append(l); continue
            try:
                a,b=float(q[1]),float(q[2]); X=q[3].lower().startswith('cross'); fw='X' if X else tuple(int(z) for z in q[3].split()); bk='X' if X else None if q[4] in('-','') else tuple(int(z) for z in q[4].split())
                if not X and (len(fw)!=3 or (bk and len(bk)!=3)): raise ValueError
            except ValueError: bad.append(l); continue
            for m in range(len(O[i])):
                if a-.6<=m+.5<=b+.6 or (b>c.L[i]-1.5 and m+.5>=a): O[i][m]=[fw,bk,q[5].lower()[:1]]
    return O,bad
def cars(c,ids,WY,PL):   # lanes of the cars per meter and direction, plus the pocket of a middle lane (painted, no car lane)
    import numpy as np,isl
    from street import Lanes,rules,cum
    LN=collections.defaultdict(list)
    def proj(P,p):
        d=P[1:]-P[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); t=np.clip(((p-P[:-1])*d).sum(1)/l**2,0,1); q=P[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); return np.r_[0,np.cumsum(l)][k]+t[k]*l[k]
    I=set(ids)
    for t,k,_,P in isl.ways(WY):
        if t=='L' and k[0] in I: G=np.array(c.P[k[0]]); LN[k[0],k[1]>0].append(tuple(sorted((proj(G,P[0]),proj(G,P[-1])))))
    miss=[i for i in ids if not LN[i,True] and not LN[i,False]]
    if miss: sys.exit('STOP: %d of %d pieces of the street are not in the lane dump: %s'%(len(miss),len(ids),miss[:20]))
    pl=Lanes(PL); rw,_=rules(pl); pk=collections.defaultdict(float)
    for q in rw:
        if q[0] in I and q[3]==4 and not c.E[q[0]]['oneway']: pk[q[0],q[1]]=q[5]
    O={}
    for i in ids:
        L=c.L[i]; n=max(1,int(round(L))); v=[]
        for m in range(n):
            s=min(max(m+.5,min(4.,L/2)),max(L-4.,L/2)); f=sum(u-1<=s<=w+1 for u,w in LN[i,True]); b=sum(u-1<=s<=w+1 for u,w in LN[i,False]); pf=m+.5>L-pk[i,1] if pk[i,1] else False; pb=m+.5<pk[i,0] if pk[i,0] else False; v.append((f,b,pf,pb))
        O[i]=v
    return O
def city():
    from street import City,cum
    c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); c.L={e['i']:float(cum(c.P[e['i']])[-1]) for e in c.E}; return c
def runs(v):   # equal neighbors together
    o=[]; 
    for m,x in enumerate(v):
        if o and o[-1][2]==x: o[-1][1]=m+1
        else: o.append([m,m+1,x])
    return o
T3=lambda z:'crossing' if z=='X' else '-' if z is None else '%d %d %d'%z
if __name__=='__main__':
    WY,PL,ST,OUT=sys.argv[1:5]; AN=sys.argv[5:]; sys.argv=['x']; c=city(); ids=[e['i'] for e in sorted(c.E,key=lambda e:-(c.P[e['i']][0][1]+c.P[e['i']][-1][1])) if e['name']==ST and not e['link']]
    A=mine(c,ids); C=cars(c,ids,WY,PL); B,bad=second(c,ids,AN) if AN else ({i:[[None,None,'']]*len(A[i]) for i in ids},[]); K=collections.Counter(); o=[]; tot=0
    for i in ids:
        ow=c.E[i]['oneway']; w=c.L[i]/len(A[i]); st=[]
        for m,(a,b,k) in enumerate(zip(A[i],B[i],C[i])):
            full=lambda z:z[0] is not None and (ow or z[0]=='X' or z[1] is not None); ra,rb=full(a),full(b); tot+=w; r='two' if ra and rb else 'one' if ra or rb else 'none'; K[r]+=w; s=a if ra else b; y=''
            if r!='none':
                if s[0]=='X': K['crossing']+=w; y='crossing'
                else:
                    h=(k[0]+k[2],k[1]+k[3]); want=(sum(s[0]),0 if ow else sum(s[1])); ok=h[0]==want[0] and (ow or h[1]==want[1]); K['cmp']+=w; K['ok']+=w*ok; K['pocket']+=w*(ok and (k[2] or k[3])); y='' if ok else 'cars %d%s, photo %d%s'%(h[0],'' if ow else '|%d'%h[1],want[0],'' if ow else '|%d'%want[1])
            if r=='two':
                n=lambda z:'X' if z[0]=='X' else (sum(z[0]),0 if ow else sum(z[1])); same=n(a)==n(b); K['agree']+=w*same
                if not same: y+=(' ; ' if y else '')+'readers differ: %s %s | %s %s'%(T3(a[0]),T3(a[1]),T3(b[0]),T3(b[1]))
            st.append(y if r!='none' else 'NOT READ')
        o+=[(i,a,b,round(c.L[i]),x) for a,b,x in runs(st) if x not in('','crossing')]
    p=lambda k:100*K[k]/tot
    print('%s: judged %.0f of %.0f m (%.1f %%), %d pieces, all in the lane dump'%(ST,K['cmp']+K['crossing'],tot,p('cmp')+p('crossing'),len(ids)))
    print('read by two %.1f %% | read by one %.1f %% | not read %.1f %% | right of what is read %.1f %% (number of lanes, %.0f m compared; %.0f m inside crossings have no lanes to compare)'%(p('two'),p('one'),p('none'),100*K['ok']/max(1,K['cmp']),K['cmp'],K['crossing']))
    print('of the right part %.0f m only through a turn lane in the middle strip that is painted but that the cars do not drive in'%K['pocket'])
    if AN: print('both readers the same number on %.1f %% of what both read; unreadable answer lines: %d %s'%(100*K['agree']/max(1,K['two']),len(bad),bad[:3]))
    csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','from','to','length','what')]+o)
    for r in sorted(o,key=lambda r:-(r[2]-r[1]))[:40]: print(*r)
