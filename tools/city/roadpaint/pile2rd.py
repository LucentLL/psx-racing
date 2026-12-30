# pile2rd.py : the readers' answers of the pile (lanepile/A.., B..) as readings rd10/pile_a.txt and rd10/pile_b.txt (A before B). Pieces that race7 has already are left out. Prints how much both read and where they differ.
import sys,glob,collections; NEW='new' in sys.argv; sys.argv=['x']; import streetnum as S; c=S.city(); P='C:/Users/mcgee/PSXWork/lanepile/'
have={int(l.split('|')[0]) for l in open('rd10/race7.txt',encoding='utf-8') if l[0].isdigit()}; bad=[]; D={}
def one(t,sg): a,b,r=[int(z) for z in t.split()]; return ' '.join([sg+'l']*a+[sg]*b+[sg+'r']*r) if sg=='>' else ' '.join([sg+'r']*r+[sg]*b+[sg+'l']*a)
for w in 'AB':
    O=[]
    for f in sorted(f for f in glob.glob(P+w+'*/answers.txt') if (int(f.replace(chr(92),'/').split('/')[-2][1:])>11)==NEW):
        for l in open(f,encoding='utf-8-sig'):
            q=[z.strip() for z in l.rstrip('\n').split('|')]
            if len(q)<6 or not q[0].isdigit(): bad+= [l] if l.strip() else []; continue
            i,a,b=int(q[0]),float(q[1]),float(q[2]); x='J' if q[3].lower().startswith('cross') else None
            try:
                if not x:
                    fw=one(q[3],'>'); bk='' if q[4] in('-','') or c.E[i]['oneway'] else one(q[4],'<'); m=' C' if 'middle lane' in l.lower() else ' Y' if 'hatched' in l.lower() else ''; x=(bk+m+' '+fw).strip()+(' ##' if c.E[i]['oneway'] else '')
            except ValueError: bad.append(l); continue
            rm=(q[6] if len(q)>6 else '').lower(); g='S' if q[5].lower().startswith('yes') or ('before and behind' in rm and 'not to be seen' in rm) else 'L'; O.append((i,a,b,x,g,(q[6] if len(q)>6 else '').replace('|','/')))
    D[w]=O
da={o[0] for o in D['A']}
for w in 'AB':
    with open(('rd10/pile2_%s.txt' if NEW else 'rd10/pile_%s.txt')%w.lower(),'w',encoding='utf-8') as h:
        for o in D[w]:
            if o[0] in have or (w=='B' and o[0] in da): continue
            h.write('%d|%.1f|%.1f|%s|%s|%s\n'%o)
print('lines A %d B %d, unreadable %d'%(len(D['A']),len(D['B']),len(bad)),bad[:3])
def per(O):
    R={}
    for i,a,b,x,g,n in O:
        for m in range(int(round(a)),int(round(b))): R[i,m]=(tuple(x.split(' ##')[0].split()) if x!='J' else 'J',g)
    return R
A,B=per(D['A']),per(D['B']); both=[k for k in A if k in B]; both2=[k for k in both if A[k][0]!='J' and B[k][0]!='J']; n=lambda x:(sum(z.startswith('>') for z in x),sum(z.startswith('<') for z in x))
print('both read %.2f km; same lanes %.1f %%, same number %.1f %%; when both are sure: same number %.1f %%'%(len(both2)/1000,100*sum(A[k][0]==B[k][0] for k in both2)/max(1,len(both2)),100*sum(n(A[k][0])==n(B[k][0]) for k in both2)/max(1,len(both2)),100*sum(n(A[k][0])==n(B[k][0]) for k in both2 if A[k][1]==B[k][1]=='S')/max(1,sum(A[k][1]==B[k][1]=='S' for k in both2))))
if NEW:   # from folder 14 on only the through lanes and the middle lane are asked: those alone, and the places where both are sure and differ
    th=lambda x:(sum(z=='>' for z in x),sum(z=='<' for z in x),'C' in x); s2=[k for k in both2 if A[k][1]==B[k][1]=='S']; d=collections.Counter((k[0],th(A[k][0]),th(B[k][0])) for k in s2 if th(A[k][0])!=th(B[k][0]))
    print('through lanes and middle lane: same %.1f %%, both sure %.1f %% of %.2f km; differ: '%(100*sum(th(A[k][0])==th(B[k][0]) for k in both2)/max(1,len(both2)),100*(1-sum(d.values())/max(1,len(s2))),len(s2)/1000)+'; '.join('%d %d m A %s B %s'%(k[0],m,k[1],k[2]) for k,m in d.most_common(12)))
if NEW:   # the control pieces (read twice and settled long before: rd10/race7.txt) and the pieces both have: through lanes and middle lane apart; bridges, crossings and "unsure" left out where it says sure
    K={}
    for l in open('rd10/race7.txt',encoding='utf-8'):
        q=l.rstrip('\n').split('|')
        if q[0].isdigit() and q[4]=='S' and q[3]!='J':
            for m in range(int(round(float(q[1]))),int(round(float(q[2])))): K.setdefault((int(q[0]),m),th(q[3].split(' ##')[0].split()))
    for w,X in(('A',A),('B',B)):
        k=[k for k in X if k in K and X[k][0]!='J']; s=[q for q in k if X[q][1]=='S']; f=lambda L,z:100*sum((th(X[q][0])[:2]==K[q][:2]) if z else (th(X[q][0])[2]==K[q][2]) for q in L)/max(1,len(L)); d=collections.Counter((q[0],K[q],th(X[q][0])) for q in s if th(X[q][0])[:2]!=K[q][:2])
        print('reader %s against the control: %.2f km, through lanes %.1f %%, middle lane %.1f %%; where sure (%.2f km) %.1f %% and %.1f %%; '%(w,len(k)/1000,f(k,1),f(k,0),len(s)/1000,f(s,1),f(s,0))+'; '.join('%d %d m control %s reader %s'%(q[0],m,q[1],q[2]) for q,m in d.most_common(6)))
    f=lambda L,z:100*sum((th(A[q][0])[:2]==th(B[q][0])[:2]) if z else (th(A[q][0])[2]==th(B[q][0])[2]) for q in L)/max(1,len(L)); print('both readers: %.2f km, through lanes %.1f %%, middle lane %.1f %%; both sure %.2f km: %.1f %% and %.1f %%'%(len(both2)/1000,f(both2,1),f(both2,0),len(s2)/1000,f(s2,1),f(s2,0)))
    for w,X in(('A',A),('B',B)): print(w,'read %.1f km (%.1f miles), not sure %.1f %%'%(len(X)/1000,len(X)/1609.3,100*sum(v[1]!='S' for v in X.values())/max(1,len(X))))
    al=lambda x:(sum(z.startswith('>') for z in x),sum(z.startswith('<') for z in x))   # all lanes of a direction: whether an exit lane or a lane behind dots is called through or turn is a matter of words
    K2={}
    for l in open('rd10/race7.txt',encoding='utf-8'):
        q=l.rstrip('\n').split('|')
        if q[0].isdigit() and q[4]=='S' and q[3]!='J':
            for m in range(int(round(float(q[1]))),int(round(float(q[2])))): K2.setdefault((int(q[0]),m),al(q[3].split(' ##')[0].split()))
    for w,X in(('A',A),('B',B)):
        s=[q for q in X if q in K2 and X[q][0]!='J' and X[q][1]=='S']; d=collections.Counter((q[0],K2[q],al(X[q][0])) for q in s if al(X[q][0])!=K2[q]); print('ALL LANES, reader %s against the control where sure: %.1f %% of %.2f km, never more than one lane apart: %s; '%(w,100*(1-sum(d.values())/max(1,len(s))),len(s)/1000,all(abs(a[0]-b_[0])<2 and abs(a[1]-b_[1])<2 for _,a,b_ in d)),'; '.join('%d %d m %s %s'%(q[0],m,q[1],q[2]) for q,m in d.most_common(6)))
    d=collections.Counter(k[0] for k in s2 if al(A[k][0])!=al(B[k][0])); print('ALL LANES, both sure: %.1f %% of %.2f km'%(100*(1-sum(d.values())/len(s2)),len(s2)/1000),d.most_common(8))
