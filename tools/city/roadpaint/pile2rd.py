# pile2rd.py : the readers' answers of the pile (lanepile/A.., B..) as readings rd10/pile_a.txt and rd10/pile_b.txt (A before B). Pieces that race7 has already are left out. Prints how much both read and where they differ.
import sys,glob,collections; sys.argv=['x']; import streetnum as S; c=S.city(); P='C:/Users/mcgee/PSXWork/lanepile/'
have={int(l.split('|')[0]) for l in open('rd10/race7.txt',encoding='utf-8') if l[0].isdigit()}; bad=[]; D={}
def one(t,sg): a,b,r=[int(z) for z in t.split()]; return ' '.join([sg+'l']*a+[sg]*b+[sg+'r']*r) if sg=='>' else ' '.join([sg+'r']*r+[sg]*b+[sg+'l']*a)
for w in 'AB':
    O=[]
    for f in sorted(glob.glob(P+w+'*/answers.txt')):
        for l in open(f,encoding='utf-8-sig'):
            q=[z.strip() for z in l.rstrip('\n').split('|')]
            if len(q)<6 or not q[0].isdigit(): bad+= [l] if l.strip() else []; continue
            i,a,b=int(q[0]),float(q[1]),float(q[2]); x='J' if q[3].lower().startswith('cross') else None
            try:
                if not x:
                    fw=one(q[3],'>'); bk='' if q[4] in('-','') else one(q[4],'<'); m=' C' if 'middle lane' in l.lower() else ' Y' if 'hatched' in l.lower() else ''; x=(bk+m+' '+fw).strip()+(' ##' if c.E[i]['oneway'] else '')
            except ValueError: bad.append(l); continue
            g='S' if q[5].lower().startswith('yes') else 'L'; O.append((i,a,b,x,g,(q[6] if len(q)>6 else '').replace('|','/')))
    D[w]=O
da={o[0] for o in D['A']}
for w in 'AB':
    with open('rd10/pile_%s.txt'%w.lower(),'w',encoding='utf-8') as h:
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
